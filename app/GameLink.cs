using System; using System.Collections.Generic; using System.ComponentModel; using System.Diagnostics; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Text.Json;
namespace WickedMap;

/// <summary>
/// 以只读方式读取游戏进程里的当前帧。只申请 VM_READ 与 QUERY 权限，代码里没有任何写入调用。
/// 只在离线单人时工作；游戏版本不符时停用。偏移量来自 BuildID 37081 的静态分析。
/// </summary>
public sealed unsafe class GameLink : IDisposable
{
    public const int SupportedBuild = 37081;
    const long RvaViewFrameType = 0x696A600, RvaComponentTypeIdType = 0x69495A0; // Il2CppClass* 所在位置
    [DllImport("kernel32", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", SetLastError = true)] static extern bool ReadProcessMemory(IntPtr h, long addr, void* buf, nint size, out nint read);

    public readonly record struct Live(int Guid, bool Gone);
    /// <summary>刷新点编号对应的 NPC；Spawned 时坐标为其实时位置。</summary>
    public readonly record struct Npc(int Guid, bool Spawned, double X, double Y, double Z);
    public sealed class Snapshot { public double X, Y, Z, Yaw; public bool Full; public List<Live> Entities = new(); public List<Npc> Npcs = new();
        /// <summary>已刷出的随机战利品：刷新点编号 → 是否已被打开或拿走。</summary>
        public Dictionary<int, (bool Opened, string Kind)> Loot = new(); }
    public string Status { get; private set; } = "未连接游戏";

    IntPtr _h; long _base; Process? _p; readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal); int[] _flags = Array.Empty<int>();

    sealed class ReadFail : Exception { }
    void Raw(long a, void* b, int n) { if (a < 0x10000 || !ReadProcessMemory(_h, a, b, n, out var r) || r != n) throw new ReadFail(); }
    T Rd<T>(long a) where T : unmanaged { T v; Raw(a, &v, sizeof(T)); return v; }
    long P(long a) { long v = Rd<long>(a); if (v < 0x10000) throw new ReadFail(); return v; }
    T[] Arr<T>(long a, int n) where T : unmanaged { if (n < 0 || n > 4_000_000) throw new ReadFail(); var r = new T[n]; if (n > 0) fixed (T* q = r) Raw(a, q, n * sizeof(T)); return r; }
    string Str(long s) { int n = Rd<int>(s + 0x10); if (n is < 0 or > 400) throw new ReadFail(); return new string(Arr<char>(s + 0x14, n)); }

    public bool Connect()
    {
        if (_h != IntPtr.Zero) { if (_p is { HasExited: false }) return true; Close(); }
        var ps = Process.GetProcessesByName("NoRestForTheWicked"); if (ps.Length == 0) { Status = "等待游戏启动"; return false; }
        try
        {
            _p = ps[0]; ProcessModule? ga = null; foreach (ProcessModule m in _p.Modules) if (m.ModuleName.Equals("GameAssembly.dll", StringComparison.OrdinalIgnoreCase)) ga = m;
            if (ga == null) { Status = "游戏正在启动"; return false; }
            var bj = Path.Combine(Path.GetDirectoryName(ga.FileName)!, "NoRestForTheWicked_Data", "StreamingAssets", "build_version.json");
            using (var d = JsonDocument.Parse(File.ReadAllText(bj))) if (d.RootElement.GetProperty("BuildID").GetInt32() is var b && b != SupportedBuild) { Status = $"游戏版本 {b} 尚未适配"; return false; }
            _base = ga.BaseAddress; _h = OpenProcess(0x0010 | 0x0400, false, _p.Id); if (_h == IntPtr.Zero) { Status = "无法读取游戏（权限不足）"; return false; }
            Status = "已找到游戏，等待进入存档"; return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or JsonException or KeyNotFoundException) { Status = "无法读取游戏：" + e.Message; return false; }
    }
    void Close() { if (_h != IntPtr.Zero) CloseHandle(_h); _h = IntPtr.Zero; _p = null; _ids.Clear(); }
    public void Dispose() => Close();

    void LoadTypes()
    {
        if (_ids.Count > 0) return;
        long st = P(P(_base + RvaComponentTypeIdType) + 0xB8), fl = P(st + 0x30); var flags = Arr<int>(fl + 0x20, Rd<int>(fl + 0x18));
        long dict = P(st + 8), ent = P(dict + 0x18); int n = Rd<int>(dict + 0x20); var raw = Arr<long>(ent + 0x20, n * 3); var tmp = new Dictionary<string, int>();
        for (int i = 0; i < n; i++) if ((int)(raw[i * 3] >> 32) >= -1 && raw[i * 3 + 1] > 0x10000) { var s = Str(raw[i * 3 + 1]); tmp[s[(s.LastIndexOf('.') + 1)..]] = (int)raw[i * 3 + 2]; }
        if (!tmp.ContainsKey("HeroComponent") || !tmp.ContainsKey("TransformComponent")) throw new ReadFail();
        _flags = flags; foreach (var k in tmp) _ids[k.Key] = k.Value;
    }
    /// <summary>战利品实体的外观编号（前 4 字节，小端）→ 实际种类；由只有一种可能的刷新点对照得出。</summary>
    static readonly Dictionary<uint, string> LootKinds = new() { [0x1AA603C9] = "大宝箱", [0x4D412B71] = "特殊宝箱", [0x61A9660F] = "中宝箱", [0xD7E1BFB6] = "小宝箱", [0xEF8D2F74] = "发光物品", [0xC9E8B08A] = "特殊发光物品" };
    long Game() { long vf = P(P(P(_base + RvaViewFrameType) + 0xB8) + 0x20); return P(P(P(vf + 0x1B0) + 0x28) + 0x448); }
    int Id(string n) => _ids.TryGetValue(n, out var v) ? v : -1;

    sealed class Frame { public long F, Store, Sparse, Tables; public int Cap, Words, PerPage; public int[] Info = Array.Empty<int>(); public ulong[] Mask = Array.Empty<ulong>(); public Dictionary<int, Tbl?> T = new(); }
    sealed class Tbl { public ulong[] Mask = Array.Empty<ulong>(); public ushort[] Pre = Array.Empty<ushort>(); public int Cols, BlockCap; public long BlockCols; }
    Frame Open(long f)
    {
        var r = new Frame { F = f, Cap = Rd<int>(f + 0x94), Words = 1 << Rd<int>(f + 0xBC), Store = P(f + 0xD8), Sparse = P(f + 0xC8) }; if (r.Cap is <= 0 or > 200000 || r.Words is < 1 or > 16) throw new ReadFail();
        r.Info = Arr<int>(P(f + 0xA0), r.Cap * 4); r.Mask = Arr<ulong>(P(f + 0xB0), r.Cap * r.Words); r.Tables = Rd<long>(r.Store); r.PerPage = Rd<int>(r.Store + 0xC); return r;
    }
    static bool Has(Frame f, int e, int c) => c >= 0 && c >> 6 < f.Words && (f.Info[e * 4 + 1] & int.MinValue) != 0 && (f.Mask[e * f.Words + (c >> 6)] >> (c & 63) & 1) != 0;
    long Comp(Frame f, int e, int c, int size)
    {
        if ((_flags[c] & 2) != 0)
        {
            int tid = f.Info[e * 4 + 3] & 0xFFFF, row = (int)((uint)f.Info[e * 4 + 3] >> 16);
            if (!f.T.TryGetValue(tid, out var t))
            {
                if (tid != 0 && f.Tables != 0 && f.PerPage > 0) { long a = P(f.Tables + tid / f.PerPage * 8) + tid % f.PerPage * 0xF8; t = new Tbl { Mask = Arr<ulong>(a + 8, 8), Pre = Arr<ushort>(a + 0x48, 8), Cols = Rd<int>(a + 0x70), BlockCols = Rd<long>(a + 0x80), BlockCap = Rd<int>(a + 0x9C) }; }
                f.T[tid] = t;
            }
            if (t != null && t.BlockCap > 0 && (t.Mask[c >> 6] >> (c & 63) & 1) != 0)
            { int col = t.Pre[c >> 6] + System.Numerics.BitOperations.PopCount(t.Mask[c >> 6] & ((1UL << (c & 63)) - 1)); return P(t.BlockCols + ((long)(row / t.BlockCap) * t.Cols + col) * 16) + (long)(row % t.BlockCap) * size; }
        }
        long s = f.Sparse + c * 0x60L; int stride = Rd<int>(s + 4), cap = Rd<int>(s + 0xC); if (stride != size || cap <= 0) throw new ReadFail();
        int d = Rd<ushort>(P(s + 0x18) + ((Rd<byte>(s + 8) & 1) != 0 ? 0 : e) * 2L); if (d == 0xFFFF) throw new ReadFail();
        return P(P(s + 0x38) + d / cap * 8L) + Rd<int>(s + 0x14) + (long)(d % cap) * stride;
    }

    /// <summary>读取一次；没有进入存档、不是离线单人或读取失败时返回 null，原因写在 Status。</summary>
    public Snapshot? Read(bool full = true)
    {
        if (!Connect()) return null;
        try
        {
            LoadTypes(); long g = Game(); if ((Rd<int>(g + 0x2C0) & 2) == 0) { Status = "当前不是离线单人，已停止读取"; return null; }
            var f = Open(P(P(P(g + 0x410) + 0x18) + 0x18)); int hero = Id("HeroComponent"), tr = Id("TransformComponent"), link = Id("LinkedEntityComponent"), box = Id("ContainerComponent"), farm = Id("FarmableResourceComponent"), pend = Id("PendingRespawnComponent"), hp = Id("SimpleHealthComponent"), spn = Id("NpcSpawnerComponent"), data = Id("EntityInstanceData128Component"), dyn = Id("DynamicallySpawnedObjectComponent"), dspn = Id("DynamicSpawnerComponent"); var spots = new Dictionary<long, int>(); var objs = new Dictionary<long, (bool, string)>();
            var s = new Snapshot { Full = full }; bool ok = false;
            for (int e = 0; e < f.Cap; e++)
            {
                bool h = Has(f, e, hero), l = full && Has(f, e, link); bool d = full && Has(f, e, dyn) && Has(f, e, box); if (!h && !l && !d) continue;
                try
                {
                    if (d)
                    {
                        objs[Rd<long>(Comp(f, e, dyn, 16))] = (Has(f, e, pend) || Rd<byte>(Comp(f, e, box, 16) + 0xD) != 0, Has(f, e, data) && LootKinds.TryGetValue(Rd<uint>(Comp(f, e, data, 128)), out var lk) ? lk : "");
                    }
                    if (l && Has(f, e, dspn)) { long made = Rd<long>(Comp(f, e, dspn, 32) + 8); if (made != 0) spots[made] = (int)Rd<long>(Comp(f, e, link, 16)); }
                    if (l) { bool gone = Has(f, e, pend) || Has(f, e, box) && Rd<byte>(Comp(f, e, box, 16) + 0xD) != 0 || Has(f, e, farm) && Has(f, e, hp) && Rd<long>(Comp(f, e, hp, 16)) <= 0; int gu = (int)Rd<long>(Comp(f, e, link, 16)); if (MapData.DoorIds.Contains(gu) && Has(f, e, data)) gone = Rd<byte>(Comp(f, e, data, 128) + 0x28) != 0; /* DoorInstanceData.IsOpen */ s.Entities.Add(new(gu, gone)); }
                    if (l && Has(f, e, spn) && MapData.MerchantIds.Contains((int)Rd<long>(Comp(f, e, link, 16))))
                    {
                        long a = Comp(f, e, spn, 96); int gid = (int)Rd<long>(a + 0x40), ni = Rd<int>(a + 8), nv = Rd<int>(a + 12); bool sp = Rd<byte>(a + 0x5B) != 0 && ni > 0 && ni < f.Cap && f.Info[ni * 4 + 1] == nv && Has(f, ni, tr);
                        if (sp) { var n = Arr<int>(Comp(f, ni, tr, 32), 3); s.Npcs.Add(new(gid, true, n[0] / 65536.0, n[1] / 65536.0, n[2] / 65536.0)); } else s.Npcs.Add(new(gid, false, 0, 0, 0));
                    }
                    if (!h || !Has(f, e, tr)) continue; var t = Arr<int>(Comp(f, e, tr, 32), 8); double x = t[0] / 65536.0, y = t[1] / 65536.0, z = t[2] / 65536.0;
                    if (!ok) { double w = t[3], qx = t[4], qy = t[5], qz = t[6]; s.X = x; s.Y = y; s.Z = z; /* 标志位 1 表示存的是四元数；平时 0x14 处直接是水平朝向（弧度，正北为 0，顺时针为正） */ s.Yaw = (t[7] & 1) != 0 ? Math.Atan2(2 * (w * qy + qx * qz), w * w + qz * qz - qx * qx - qy * qy) : qy / 65536.0; ok = true; }
                }
                catch (ReadFail) { }
            }
            foreach (var (made, spot) in spots) if (objs.TryGetValue(made, out var op)) s.Loot[spot] = op;
            if (!ok) { Status = "等待进入存档"; return null; }
            Status = "已连接"; return s;
        }
        catch (ReadFail) { Status = "等待进入存档"; return null; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { Close(); Status = "与游戏的连接已断开"; return null; }
    }
    /// <summary>游戏内时钟（秒）。</summary>
    double Clock(long frame) => Rd<long>(P(frame + 0x368) + 0xAE0) / 1e7;
    public string ClockTest() { if (!Connect()) return Status; long f() => P(P(P(Game() + 0x410) + 0x18) + 0x18); double a = Clock(f()); var w = Stopwatch.StartNew(); System.Threading.Thread.Sleep(8000); double b = Clock(f()); return $"game {TimeSpan.FromSeconds(b)} 每现实秒 {(b - a) / w.Elapsed.TotalSeconds:0.000}"; }
    /// <summary>诊断用：逐级走一遍指针，指出断在哪一步。</summary>
    public string Trace()
    {
        var sb = new StringBuilder(); if (!Connect()) return Status; long Step(string n, long a) { try { long v = Rd<long>(a); sb.AppendLine($"{n}: {v:X}"); return v; } catch (ReadFail) { sb.AppendLine($"{n}: 读不到 {a:X}"); return 0; } }
        sb.AppendLine($"base {_base:X}"); long c = Step("ComponentTypeId class", _base + RvaComponentTypeIdType), cs = Step("statics", c + 0xB8); Step("dict", cs + 8); Step("flags", cs + 0x30);
        long v = Step("ViewFrame class", _base + RvaViewFrameType), vs = Step("statics", v + 0xB8), i = Step("instance", vs + 0x20), a1 = Step("+1B0", i + 0x1B0), a2 = Step("+28", a1 + 0x28), g = Step("game +448", a2 + 0x448); Step("flags2C0", g + 0x2C0); long va = Step("+410", g + 0x410), fr = Step("+18", va + 0x18); Step("predicted +18", fr + 0x18);
        try { LoadTypes(); sb.AppendLine($"types {_ids.Count}: " + string.Join(' ', _ids)); } catch (ReadFail) { sb.AppendLine("LoadTypes 失败"); }
        try
        {
            long f0 = Rd<long>(fr + 0x18); sb.AppendLine($"used {Rd<int>(f0 + 0x88)} free {Rd<int>(f0 + 0x8C)} cap {Rd<int>(f0 + 0x94)} capA {Rd<int>(f0 + 0x98)} info {Rd<long>(f0 + 0xA0):X} mask {Rd<long>(f0 + 0xB0):X} msize {Rd<int>(f0 + 0xB8)} shift {Rd<int>(f0 + 0xBC)} blk {Rd<int>(f0 + 0xC0)} sparse {Rd<long>(f0 + 0xC8):X} n {Rd<int>(f0 + 0xD0)} store {Rd<long>(f0 + 0xD8):X}");
            long st = Rd<long>(f0 + 0xD8); void Dump(string n, long a, int c) { try { sb.AppendLine(n + ": " + string.Join(' ', Arr<long>(a, c).Select(q => q.ToString("X")))); } catch (ReadFail) { sb.AppendLine(n + " 失败"); } }
            Dump("store", st, 8); Dump("sparse", Rd<long>(f0 + 0xC8), 24); Dump("info", Rd<long>(f0 + 0xA0), 16); Dump("mask", Rd<long>(f0 + 0xB0), 16);
            var f = Open(f0); sb.AppendLine($"cap {f.Cap} words {f.Words} perPage {f.PerPage} info: " + string.Join(' ', f.Info[..32].Select(q => q.ToString("X"))) + " mask: " + string.Join(' ', f.Mask[..16].Select(q => q.ToString("X"))));
            foreach (var k in _ids) { int cnt = 0, first = -1; for (int e = 0; e < f.Cap; e++) if (Has(f, e, k.Value)) { cnt++; if (first < 0) first = e; } if (cnt > 0) { string r; try { r = $"{Comp(f, first, k.Value, (_flags[k.Value] & 2) != 0 ? 4 : Rd<int>(f.Sparse + k.Value * 0x60L + 4)):X}"; } catch (ReadFail) { r = "失败"; } sb.Append($"{k.Key}={cnt}(fl{_flags[k.Value]},{r}) "); } } sb.AppendLine();
        }
        catch (ReadFail) { sb.AppendLine("帧读取失败"); }
        return sb.ToString();
    }
    /// <summary>诊断用：列出玩家附近实体的编号、位置和组件。</summary>
    public string Probe(double radius)
    {
        var sb = new StringBuilder(); var s = Read(); sb.AppendLine(Status); if (s == null) return sb.ToString(); sb.AppendLine($"player {s.X:0.00} {s.Y:0.00} {s.Z:0.00} yaw {s.Yaw:0.00} linked {s.Entities.Count}");
        try
        {
            var f = Open(P(P(P(Game() + 0x410) + 0x18) + 0x18)); int tr = Id("TransformComponent"), link = Id("LinkedEntityComponent");
            for (int e = 0; e < f.Cap; e++) if (Has(f, e, tr)) try { var t = Arr<int>(Comp(f, e, tr, 32), 3); double x = t[0] / 65536.0, y = t[1] / 65536.0, z = t[2] / 65536.0; if (Math.Abs(x - s.X) > radius || Math.Abs(z - s.Z) > radius) continue; var n = new List<string>(); foreach (var k in _ids) if (Has(f, e, k.Value)) n.Add(k.Key.Replace("Component", "")); sb.AppendLine($"{e} id={(Has(f, e, link) ? Rd<long>(Comp(f, e, link, 16)) : 0)} {x:0.00} {y:0.00} {z:0.00} {string.Join(',', n)}"); } catch (ReadFail) { }
        }
        catch (ReadFail) { sb.AppendLine("读取失败"); }
        return sb.ToString();
    }
    /// <summary>诊断用：导出全部带编号的实体和几个状态组件的原始内容。</summary>
    public string DumpLinked()
    {
        var sb = new StringBuilder(); if (!Connect()) return Status; LoadTypes(); if ((Rd<int>(Game() + 0x2C0) & 2) == 0) return "不是离线单人";
        var f = Open(P(P(P(Game() + 0x410) + 0x18) + 0x18)); int link = Id("LinkedEntityComponent"); string[] raw = { "PendingRespawnComponent", "RespawnableEntityComponent", "SimpleHealthComponent", "ContainerComponent", "LootContainerComponent", "FarmableResourceComponent", "InteractableComponent", "NpcSpawnerComponent", "EntityInstanceData128Component", "DynamicSpawnerComponent", "DynamicallySpawnedObjectComponent", "SpawnerRefComponent" };
        for (int e = 0; e < f.Cap; e++) if (Has(f, e, link) || Has(f, e, Id("DynamicallySpawnedObjectComponent"))) try
            {
                sb.Append($"{(Has(f, e, link) ? Rd<long>(Comp(f, e, link, 16)) : 0)}\t#{e}/{f.Info[e * 4 + 1]},"); foreach (var k in _ids) if (Has(f, e, k.Value)) sb.Append(k.Key.Replace("Component", "")).Append(',');
                foreach (var r in raw) if (Has(f, e, Id(r))) { int size = Rd<int>(f.Sparse + Id(r) * 0x60L + 4); sb.Append($"\t{r}:{Convert.ToHexString(Arr<byte>(Comp(f, e, Id(r), size), size))}"); }
                sb.AppendLine();
            }
            catch (ReadFail) { sb.AppendLine("失败"); }
        return sb.ToString();
    }
}
