using System; using System.Collections.Generic; using System.IO; using System.Text.Json;
namespace WickedMap;

public enum MapShape { Circle, Square }
/// <summary>图标说明放在小地图的哪一侧。</summary>
public enum TipSide { Top, Bottom, Left, Right }
public enum CollectedMode { Hide, Dim, Keep }

public sealed class Settings
{
    public MapShape Shape { get; set; } = MapShape.Circle;
    public double Size { get; set; } = 300; public double Opacity { get; set; } = 0.85; public double Zoom { get; set; } = 3; public double IconSize { get; set; } = 15;
    public double Left { get; set; } = double.NaN; public double Top { get; set; } = double.NaN;
    /// <summary>切出游戏时隐藏。</summary>
    public bool FollowGame { get; set; } = true;
    /// <summary>游戏退出后自动关闭。</summary>
    public bool ExitWithGame { get; set; } = true;
    /// <summary>启动时检查更新；发现后直接安装。</summary>
    public bool CheckUpdate { get; set; } = true; public bool AutoInstall { get; set; }
    public bool ShowLootSpots { get; set; }
    /// <summary>显示任务目标；路线；可接任务；玩家指定的目标（空为自动选最近的）。</summary>
    public bool ShowQuests { get; set; } = true; public bool QuestIcon { get; set; } = true; public bool GuardMouse { get; set; } = true; public bool ShowRoute { get; set; } = true; public bool ShowNewQuests { get; set; } public string QuestPick { get; set; } = "";
    public TipSide TipSide { get; set; } = TipSide.Bottom;
    public bool RotateWithPlayer { get; set; }
    public double Turn { get; set; }
    public CollectedMode Collected { get; set; } = CollectedMode.Hide;
    /// <summary>是否只读连接游戏进程；默认关闭，由玩家自己打开。</summary>
    public bool ConnectGame { get; set; }
    public bool AutoCollect { get; set; } = true;
    public double RespawnMinutes { get; set; } = 60;
    public bool ShowTimer { get; set; } = true; public bool ShowHeight { get; set; } = true;
    public HashSet<string> Hidden { get; set; } = new() { "梯子", "床", "加工台", "公共箱", "出入口", "篝火", "其他" };
    /// <summary>点位标识 → 采集时间（UTC）。</summary>
    public Dictionary<string, DateTime> Taken { get; set; } = new();

    /// <summary>设置存在注册表里，不生成文件；旧版的 settings.json 只在第一次运行时读取一次。</summary>
    const string KeyName = @"Software\WickedMap"; static string OldFile => Path.Combine(AppContext.BaseDirectory, "settings.json"); static bool _erased;
    static readonly JsonSerializerOptions Opt = new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    public static Settings Load() { var s = Read(); s._own = true; return s; }
    bool _own; // 只有从注册表读出来的设置才写回，开发测试里临时建的设置不能覆盖玩家的
    static Settings Read()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(KeyName); var t = k?.GetValue("Settings") as string; if (t == null && File.Exists(OldFile)) t = File.ReadAllText(OldFile);
            if (t != null) return (JsonSerializer.Deserialize<Settings>(t, Opt) ?? new()).Clamp();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return new();
    }
    Settings Clamp()
    {
        Size = Math.Clamp(Size, 140, 900); Opacity = Math.Clamp(Opacity, 0.15, 1); Zoom = Math.Clamp(Zoom, 0.4, 16);
        IconSize = Math.Clamp(IconSize, 8, 32); if (!Enum.IsDefined(TipSide)) TipSide = TipSide.Bottom; RespawnMinutes = Math.Clamp(RespawnMinutes, 1, 1440); return this;
    }
    public void Save()
    {
        if (_erased || !_own) return;
        try { using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(KeyName); k.SetValue("Settings", JsonSerializer.Serialize(this, Opt)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }
    /// <summary>删除保存的设置；本次运行不再写回。</summary>
    public static void Erase() { _erased = true; Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(KeyName, false); }
}
