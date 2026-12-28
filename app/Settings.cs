using System; using System.Collections.Generic; using System.IO; using System.Text.Json;
namespace WickedMap;

public enum MapShape { Circle, Square }
public enum CollectedMode { Hide, Dim, Keep }

public sealed class Settings
{
    public MapShape Shape { get; set; } = MapShape.Circle;
    public double Size { get; set; } = 300; public double Opacity { get; set; } = 0.85; public double Zoom { get; set; } = 3; public double IconSize { get; set; } = 15;
    public double Left { get; set; } = double.NaN; public double Top { get; set; } = double.NaN;
    public bool ShowLootSpots { get; set; }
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

    static readonly string PathName = Path.Combine(AppContext.BaseDirectory, "settings.json");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    public static Settings Load()
    {
        try { if (File.Exists(PathName)) return (JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathName), Opt) ?? new()).Clamp(); }
        catch (Exception) { try { File.Copy(PathName, PathName + ".bad", true); } catch (IOException) { } }
        return new();
    }
    Settings Clamp()
    {
        Size = Math.Clamp(Size, 140, 900); Opacity = Math.Clamp(Opacity, 0.15, 1); Zoom = Math.Clamp(Zoom, 0.4, 16);
        IconSize = Math.Clamp(IconSize, 8, 32); RespawnMinutes = Math.Clamp(RespawnMinutes, 1, 1440); return this;
    }
    public void Save()
    {
        try { var t = PathName + ".tmp"; File.WriteAllText(t, JsonSerializer.Serialize(this, Opt)); File.Move(t, PathName, true); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
