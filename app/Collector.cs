using System; using System.Collections.Generic; using System.Linq;
namespace WickedMap;

/// <summary>用实体编号对照游戏当前帧，得出已加载区域里每个点的真实状态。</summary>
public sealed class Collector
{
    const int Stable = 6; // 区域加载后连续确认的次数，避免加载途中误判
    readonly Dictionary<string, int> _loaded = new(); readonly HashSet<string> _seen = new(); List<IGrouping<string, Pt>>? _areas;
    /// <summary>拿走后实体会直接消失的点。</summary>
    static bool Leaves(Pt p) => p.Once || p.Cat is "宝箱" or "发光物品" or "关键道具" or "上锁的门";
    /// <returns>需要保存的采集记录有变化时返回 true。</returns>
    public bool Update(Settings s, GameLink.Snapshot snap, Dictionary<string, bool> live)
    {
        _areas ??= MapData.Points.Where(p => p.Area != "").GroupBy(p => p.Area).ToList();
        var now = new Dictionary<int, bool>(); foreach (var e in snap.Entities) now[e.Guid] = e.Gone; var npc = new Dictionary<int, GameLink.Npc>(); foreach (var n in snap.Npcs) npc[n.Guid] = n;
        bool changed = false; live.Clear(); MapData.ClearLive();
        foreach (var a in _areas)
        {
            int total = 0, hit = 0; foreach (var p in a) if (p.Variant == 0 && p.Cat != "商人" && !Leaves(p)) { total++; if (now.ContainsKey(p.Guid)) hit++; }
            int c = _loaded[a.Key] = total > 0 && hit * 10 >= total * 9 ? Math.Min(_loaded.GetValueOrDefault(a.Key) + 1, Stable) : 0; bool ready = c >= Stable;
            foreach (var p in a)
            {
                if (p.Rep != p) continue;
                if (p.Cat == "商人")
                {
                    bool any = false; foreach (var q in p.Members) if (npc.TryGetValue(q.Guid, out var n)) { if (!any) { p.LX = q.X; p.LY = q.Y; p.LZ = q.Z; } any = true; if (n.Spawned) { p.Here = true; p.LX = n.X; p.LY = n.Y; p.LZ = n.Z; break; } }
                    p.Absent = !any && ready; continue;
                }
                bool exists = false, left = false; foreach (var q in p.Members) if (now.TryGetValue(q.Guid, out bool g)) { exists = true; if (!g) left = true; }
                if (!exists && !ready) continue; bool variant = p.Members.All(q => q.Variant > 0); if (exists) p.Here = true;
                if (!exists && variant && !_seen.Contains(p.Id)) { p.Absent = true; continue; } // 这次没有出现的变体，不画也不记成已采集
                if (!p.Takeable || !s.AutoCollect) continue;
                if (!exists && !variant && !Leaves(p)) continue; // 会刷新的资源采集后实体仍在，查不到只说明区域没载全
                live[p.Id] = !left; if (left) { _seen.Add(p.Id); foreach (var q in p.Members) changed |= s.Taken.Remove(q.Id); }
                else if (!s.Taken.ContainsKey(p.Id)) { s.Taken[p.Id] = DateTime.UtcNow; changed = true; }
            }
        }
        foreach (var (g, o) in snap.Loot) if (MapData.Loot.TryGetValue(g, out var p)) { p.Opened = o.Opened; if (o.Kind != "") { p.Kind = o.Kind; p.Cat = o.Kind.Contains("箱") ? "宝箱" : "发光物品"; } MapData.Spawned[g] = p; }
        // 刷新点还在、东西却没了：已被拿走或这一轮没有刷出
        foreach (var g in MapData.Spawned.Keys.ToList()) if (now.ContainsKey(g) && !snap.Loot.ContainsKey(g)) MapData.Spawned.Remove(g);
        return changed;
    }
    public void Reset() { _loaded.Clear(); _seen.Clear(); }
}
