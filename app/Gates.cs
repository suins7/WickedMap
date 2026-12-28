using System; using System.Collections.Generic; using System.Linq; using System.Text.Json;
namespace WickedMap;

/// <summary>一处挡路的东西当前的规则。Fwd、Back 是沿朝向和逆朝向通过时的原因，空字符串表示能过。</summary>
public readonly record struct GateRule(string Fwd, string Back) { public static readonly GateRule Free = new("", ""); }

/// <summary>门、吊桥、可踢下的梯子和带任务条件的传送口。根据游戏里的开关记录和任务状态判断能不能通过。</summary>
public static class Gates
{
    public enum Type { Door, Bridge, Ladder, Teleport }
    /// <summary>一个条件：任务或步骤的状态编号、要求的状态、是否取反、是否为“或”。编号 -1 表示本版本没有这个任务（按未开始算），0 表示无法判断的条件。</summary>
    public readonly record struct Cond(long Id, int State, bool Invert, bool Or);
    public readonly record struct Variant(int Guid, bool Open, int Mode, int Side, long Key, bool Lever, Cond[] Conds);
    public sealed record Gate(Type Type, double X, double Y, double Z, double FX, double FZ, Variant[] Variants, Cond[] Conds) { public long Key { get; } = Variants.Select(v => v.Key).FirstOrDefault(k => k != 0); }
    /// <summary>钥匙、它的拾取点和出现条件，以及用它的门。</summary>
    public sealed record KeyInfo(long Id, int Box, Cond[] Conds, Gate[] Doors);
    public static readonly Dictionary<int, KeyInfo> KeyBoxes = new(); public static readonly Dictionary<int, Gate> DoorOf = new();
    public enum KeyState { Unknown, There, NotYet, Have, Used, Missing }
    public static readonly List<Gate> All = new(); public static readonly HashSet<int> Doors = new(), Ladders = new();
    /// <summary>从游戏读到的状态。Live 是已加载物件的当前开关，Saved 是存档里没加载物件的开关，Quests 是任务状态。</summary>
    public sealed class State { public Dictionary<int, bool> Live = new(), Saved = new(); public Dictionary<long, long>? Quests; /* 背包和存档共用物品栏里的物品数量；null 为没读到 */ public Dictionary<long, int>? Items; /* 钥匙拾取点是否已拿走 */ public Dictionary<int, bool> Boxes = new(); public bool? IsOpen(int g) => Live.TryGetValue(g, out bool b) || Saved.TryGetValue(g, out b) ? b : null; }

    public static Cond[] ReadConds(JsonElement e) => e.EnumerateArray().Select(c => new Cond(long.Parse(c[0].GetString()!), c[1].GetInt32(), c[2].GetInt32() != 0, c[3].GetInt32() == 1)).ToArray();
    public static void Load()
    {
        using var d = JsonDocument.Parse(MapData.Open("gates.json")); var r = d.RootElement; double N(JsonElement e, int i) => e[i].GetDouble();
        Cond[] C(JsonElement e) => ReadConds(e);
        foreach (var e in r.GetProperty("doors").EnumerateArray()) { var v = e[4].EnumerateArray().Select(x => new Variant(x[0].GetInt32(), x[1].GetInt32() != 0, x[2].GetInt32(), x[3].GetInt32(), long.Parse(x[4].GetString()!), x[5].GetInt32() != 0, C(x[6]))).ToArray(); foreach (var x in v) Doors.Add(x.Guid); All.Add(new(v[0].Mode == 2 ? Type.Bridge : Type.Door, N(e, 0), N(e, 1), N(e, 2), Math.Sin(N(e, 3)), Math.Cos(N(e, 3)), v, Array.Empty<Cond>())); }
        foreach (var e in r.GetProperty("ladders").EnumerateArray()) { int g = (int)e[3].GetInt64(); Ladders.Add(g); All.Add(new(Type.Ladder, N(e, 0), N(e, 1), N(e, 2), 0, 0, new[] { new Variant(g, false, 0, 0, 0, false, Array.Empty<Cond>()) }, Array.Empty<Cond>())); }
        foreach (var e in r.GetProperty("teleports").EnumerateArray()) All.Add(new(Type.Teleport, N(e, 0), N(e, 1), N(e, 2), 0, 0, Array.Empty<Variant>(), C(e[3])));
        foreach (var g in All) foreach (var v in g.Variants) DoorOf[v.Guid] = g;
        foreach (var e in r.GetProperty("keys").EnumerateArray()) { long id = long.Parse(e[0].GetString()!); KeyBoxes[e[1].GetInt32()] = new(id, e[1].GetInt32(), C(e[2]), All.Where(g => g.Key == id).ToArray()); }
    }
    /// <summary>门当前是否开着；null 表示没有读到，也不是一开始就开着的门。</summary>
    public static bool? IsOpen(Gate g, State s)
    {
        var now = g.Variants.Where(v => s.Live.ContainsKey(v.Guid)).ToArray(); if (now.Length == 0) now = g.Variants.Where(v => s.Saved.ContainsKey(v.Guid)).ToArray();
        return now.Length > 0 ? now.Any(v => s.IsOpen(v.Guid) == true) : g.Variants.All(v => v.Open) ? true : null;
    }
    /// <summary>比对背包、门的开关和拾取点，得出这把钥匙的情况。</summary>
    public static KeyState StateOf(KeyInfo k, State s)
    {
        int open = k.Doors.Count(d => IsOpen(d, s) == true); bool have = s.Items != null && s.Items.GetValueOrDefault(k.Id) > 0; if (k.Doors.Length > 0 && open == k.Doors.Length) return KeyState.Used; if (have) return KeyState.Have;
        if (s.Items == null) return KeyState.Unknown; if (open > 0) return KeyState.Used; // 只剩一把时，开过其中一扇就用掉了
        if (s.Boxes.GetValueOrDefault(k.Box)) return KeyState.Missing; return Pass(k.Conds, s) == false ? KeyState.NotYet : KeyState.There;
    }
    public static string Say(KeyState k) => k switch { KeyState.There => "还没拿", KeyState.NotYet => "任务条件没满足，现在不出现", KeyState.Have => "在背包里", KeyState.Used => "门已经开了，用不到了", KeyState.Missing => "已拿走，但不在背包里", _ => "" };
    /// <summary>条件是否满足；null 表示无法判断。</summary>
    public static bool? Pass(Cond[] cs, State s)
    {
        bool? r = true; bool first = true; foreach (var c in cs)
        {
            bool? v = c.Id == 0 || s.Quests == null ? null : ((c.Id == -1 ? 0 : s.Quests.GetValueOrDefault(c.Id)) == c.State) != c.Invert;
            if (first && c.Or) r = v; else if (c.Or) r = r == true || v == true ? true : r == null || v == null ? null : false; else r = r == false || v == false ? false : r == null || v == null ? null : true; first = false;
        }
        return r;
    }
    public static GateRule Rule(Gate g, State s)
    {
        if (g.Type == Type.Teleport) return Pass(g.Conds, s) == false ? new("任务还没到这一步", "任务还没到这一步") : GateRule.Free;
        if (g.Type == Type.Ladder) return s.IsOpen(g.Variants[0].Guid) == true ? GateRule.Free : new("梯子要先从上面放下", ""); // Fwd 为向上
        // 同一位置可能有几个互相替换的门：先看当前加载的，再看存档里的
        var now = g.Variants.Where(v => s.Live.ContainsKey(v.Guid)).ToArray(); if (now.Length == 0) now = g.Variants.Where(v => s.Saved.ContainsKey(v.Guid)).ToArray(); bool known = now.Length > 0;
        if (known ? now.Any(v => s.IsOpen(v.Guid) == true) : g.Variants.All(v => v.Open)) return GateRule.Free; var d = (known ? now : g.Variants).OrderBy(v => v.Open).First(); // 存档里可能同时留有几个阶段的记录，优先按关着的那个算
        if (d.Lever) return new("要先拉动机关", "要先拉动机关"); if (d.Mode == 1) return new("要先触发机关", "要先触发机关"); var ok = Pass(d.Conds, s); if (ok == false) return new("任务还没到这一步", "任务还没到这一步"); if (d.Key != 0 && !(s.Items?.GetValueOrDefault(d.Key) > 0)) { var w = s.Items == null ? "锁着，需要钥匙" : "锁着，钥匙不在背包里"; return new(w, w); }
        if (d.Mode == 2) return new("", "吊桥要先从对面放下"); if (d.Side == 1) return new("只能从另一侧打开", ""); if (d.Side == 2) return new("", "只能从另一侧打开"); return GateRule.Free;
    }
    public static GateRule[] Rules(State s) => All.Select(g => Rule(g, s)).ToArray();
}
