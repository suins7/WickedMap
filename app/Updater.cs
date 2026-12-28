using System; using System.Diagnostics; using System.IO; using System.IO.Compression; using System.Linq; using System.Net.Http; using System.Reflection; using System.Security.Cryptography; using System.Text.Json; using System.Threading; using System.Threading.Tasks;
namespace WickedMap;

/// <summary>
/// 从 GitHub 发布页更新自己。仓库地址在编译时写死；只发送普通的下载请求，不上传任何内容。
/// 下载包校验通过后，由新程序在旧程序退出后完成替换；更新期间旁边会短暂出现两个临时文件，完成后自动删除。
/// </summary>
public static class Updater
{
    public sealed record Release(Version Version, string Url, long Size, string Sha);
    public static readonly string Repo = Meta("Repo"); static string _api = "https://api.github.com", _web = "https://github.com"; const long MaxSize = 100L << 20;
    static string Meta(string k) => typeof(Updater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == k)?.Value ?? "";
    public static bool Enabled => Repo.Split('/') is { Length: 2 } p && p.All(s => s.Length > 0); public static string Page => $"https://github.com/{Repo}/releases";
    public static Version Current { get; } = Norm(typeof(Updater).Assembly.GetName().Version ?? new());
    public static Release? Latest { get; private set; } public static string Status { get; private set; } = ""; public static bool Busy { get; private set; } public static event Action? Changed;
    static Version Norm(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build)); static void Say(string s) { Status = s; Changed?.Invoke(); }
    static string Exe => Environment.ProcessPath!; static string Side(string exe, string ext) => Path.Combine(Path.GetDirectoryName(exe)!, Path.GetFileNameWithoutExtension(exe) + ext);
    static HttpClient Http(int seconds) { var h = new HttpClient { Timeout = TimeSpan.FromSeconds(seconds) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("WickedMap"); return h; }

    /// <summary>找出版本号最高的发布（包括标为测试版的）；没有更新时返回 null。</summary>
    public static async Task<Release?> Find()
    {
        using var h = Http(20); h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json"); using var d = JsonDocument.Parse(await h.GetStringAsync($"{_api}/repos/{Repo}/releases?per_page=20")); Release? best = null;
        foreach (var r in d.RootElement.EnumerateArray())
        {
            if (r.GetProperty("draft").GetBoolean() || !Version.TryParse((r.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V'), out var v)) continue; v = Norm(v); if (v <= Current || best != null && v <= best.Version) continue;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
            {
                string url = a.GetProperty("browser_download_url").GetString() ?? "", sha = a.TryGetProperty("digest", out var g) ? g.GetString() ?? "" : ""; long size = a.GetProperty("size").GetInt64();
                if (a.GetProperty("name").GetString() == $"WickedMap-{v}.zip" && url.StartsWith($"{_web}/{Repo}/releases/download/", StringComparison.OrdinalIgnoreCase) && sha.StartsWith("sha256:") && size is > 0 and < MaxSize) best = new(v, url, size, sha[7..]);
            }
        }
        return best;
    }
    /// <summary>下载、校验并解出新程序，放在当前程序旁边。返回它的路径。</summary>
    static async Task<string> Download(Release r)
    {
        using var h = Http(600); using var res = await h.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead); res.EnsureSuccessStatusCode(); using var ms = new MemoryStream(); using (var s = await res.Content.ReadAsStreamAsync())
        { var buf = new byte[1 << 16]; int n, last = -1; while ((n = await s.ReadAsync(buf)) > 0) { ms.Write(buf, 0, n); if (ms.Length > r.Size) throw new InvalidDataException("下载的文件大小不对"); int p = (int)(ms.Length * 100 / r.Size); if (p != last) Say($"正在下载 {last = p}%"); } }
        if (ms.Length != r.Size || !Convert.ToHexString(SHA256.HashData(ms.ToArray())).Equals(r.Sha, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("下载的文件不完整");
        ms.Position = 0; using var z = new ZipArchive(ms); var e = z.Entries.SingleOrDefault(x => x.FullName == "WickedMap.exe"); if (e == null || e.Length > MaxSize * 2) throw new InvalidDataException("下载包里没有 WickedMap.exe");
        var to = Side(Exe, ".update.exe"); try { using (var o = File.Create(to)) using (var i = e.Open()) i.CopyTo(o); if (!Is(to, r.Version)) throw new InvalidDataException("下载的程序版本不对"); return to; } catch { Delete(to); throw; }
    }
    static bool Is(string f, Version? v) { var i = FileVersionInfo.GetVersionInfo(f); return i.ProductName == "WickedMap" && (v == null || i.FileMajorPart == v.Major && i.FileMinorPart == v.Minor && i.FileBuildPart == v.Build); }

    /// <summary>检查更新；结果写在 Status 和 Latest。</summary>
    public static async Task Check()
    {
        if (!Enabled || Busy) return; Busy = true; Say("正在检查更新");
        try { Latest = await Find(); Busy = false; Say(Latest == null ? "已经是最新版本" : $"发现新版本 {Latest.Version}"); } catch (Exception e) when (Known(e)) { Busy = false; Say("检查失败，可能连不上 GitHub"); }
    }
    static bool Known(Exception e) => e is HttpRequestException or TaskCanceledException or JsonException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException or System.ComponentModel.Win32Exception or FormatException;
    /// <summary>下载并启动新程序；返回 true 后调用方应立即退出，让新程序完成替换。</summary>
    public static async Task<bool> Install(params string[] next)
    {
        if (Latest == null || Busy) return false; Busy = true; string f = "";
        try { f = await Download(Latest); Say("正在重新启动"); Start(f, new[] { "--replace", Environment.ProcessId.ToString(), Exe }.Concat(next).ToArray()); return true; }
        catch (Exception e) when (Known(e)) { if (f != "") Delete(f); Busy = false; Say(e is UnauthorizedAccessException ? "更新失败：没有权限写入程序所在的文件夹" : e is InvalidDataException ? "更新失败：" + e.Message : "更新失败，可能连不上 GitHub，或文件夹不能写入"); return false; }
    }
    static void Start(string f, params string[] a) { var i = new ProcessStartInfo(f) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(f)! }; foreach (var x in a) i.ArgumentList.Add(x); Process.Start(i)?.Dispose(); }
    static bool Delete(string f) { for (int i = 0; i < 40; i++) try { File.Delete(f); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(250); } return false; }

    /// <summary>新程序以 --replace 启动时执行：等旧程序退出，备份、替换，失败则还原，然后启动目标程序。</summary>
    public static int Replace(string[] a)
    {
        string to = Path.GetFullPath(a[2]), old = Side(to, ".old"); if (!int.TryParse(a[1], out int pid) || Side(to, ".update.exe") != Path.GetFullPath(Exe) || !File.Exists(to) || !Is(to, null)) return 1;
        try { using var p = Process.GetProcessById(pid); if (!p.WaitForExit(20000)) return 1; } catch (ArgumentException) { } // 旧程序已经退出
        bool ok = false; for (int i = 0; i < 40 && !ok; i++) try { File.Move(to, old, true); try { File.Copy(Exe, to); ok = true; } catch { if (File.Exists(to)) File.Delete(to); File.Move(old, to); throw; } } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(250); }
        if (!File.Exists(to)) return 1; Start(to, ok ? a.Skip(3).DefaultIfEmpty("--updated").ToArray() : new[] { "--update-failed" }); return ok ? 0 : 1;
    }
    /// <summary>清掉上次更新留下的两个临时文件。</summary>
    public static void Clean() { foreach (var f in new[] { Side(Exe, ".update.exe"), Side(Exe, ".old") }) if (File.Exists(f)) Delete(f); }
    /// <summary>开发用：从本机模拟的发布页走完整个更新。只接受 127.0.0.1。</summary>
    public static int Test(string[] a)
    {
        var u = new Uri(a[1]); if (u.Host != "127.0.0.1" || !Enabled) return 1; _api = _web = $"http://127.0.0.1:{u.Port}"; bool go = false; Task.Run(async () => { await Check(); File.AppendAllText(a[2], $"{Current} {Status}\n"); if (Latest != null) { go = await Install("--version", a[2]); File.AppendAllText(a[2], Status + "\n"); } }).Wait(); return go ? 0 : 2;
    }
}
