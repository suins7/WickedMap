using System; using System.Collections.Generic; using System.Linq; using System.Text.Json; using System.Threading; using System.Threading.Tasks;
namespace WickedMap;

public enum QuestKind { New, TurnIn, Objective }
/// <summary>一个任务目标；Exact 为 false 时位置来自静态数据，对象可能不在那里。</summary>
public sealed record QuestTarget(string Key, QuestKind Kind, double X, double Y, double Z, bool Exact, string Quest = "", string Title = "");
/// <summary>任务列表里的一项：进行中的任务，或可以接的新任务。</summary>
public sealed record QuestEntry(string Id, string Title, bool New, List<QuestTarget> Targets);
public sealed record QuestRoute(QuestTarget Target, List<PathGraph.Leg>? Legs, double Length, List<PathGraph.Block> Blocks);

/// <summary>把游戏维护的任务目标换算成坐标，并在后台计算去目标的路线。</summary>
public sealed class QuestGuide
{
    public readonly record struct Raw(int List, long Target, int Type, long Handle);
    /// <summary>游戏地图上的任务标记：Src 0 固定坐标，1 物件，2 NPC 刷新点。</summary>
    readonly record struct Marker(int Src, double X, double Y, double Z, int Id, Gates.Cond[] Conds, bool Only); sealed record Step(long Id, long State, Marker[] Marks); sealed record Def(long Id, string Title, int Category, long State, Marker[] Marks, Step[] Steps);
    static readonly List<Def> _defs = new(); static readonly HashSet<int> _markNpcs = new();
    static readonly Dictionary<int, (double X, double Y, double Z)> _pos = new(); static readonly Dictionary<long, List<int>> _npcs = new();
    public static void LoadTargets()
    {
        using var d = JsonDocument.Parse(MapData.Open("targets.json"));
        foreach (var e in d.RootElement.EnumerateArray()) { int g = (int)e[0].GetInt64(); _pos[g] = (e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble()); if (long.TryParse(e[4].GetString(), out long n)) { if (!_npcs.TryGetValue(n, out var l)) _npcs[n] = l = new(); l.Add(g); } }
        using var q = JsonDocument.Parse(MapData.Open("quests.json")); long L(JsonElement e) => long.Parse(e.GetString()!);
        Marker[] M(JsonElement e) => e.EnumerateArray().Select(m => new Marker(m[0].GetInt32(), m[1].GetDouble(), m[2].GetDouble(), m[3].GetDouble(), (int)m[4].GetInt64(), Gates.ReadConds(m[5]), m[6].GetInt32() != 0)).ToArray();
        foreach (var e in q.RootElement.EnumerateArray()) _defs.Add(new(L(e[0]), e[1].GetString()!, e[2].GetInt32(), L(e[3]), M(e[4]), e[5].EnumerateArray().Select(s => new Step(L(s[0]), L(s[1]), M(s[2]))).ToArray()));
        foreach (var m in _defs.SelectMany(d => d.Marks.Concat(d.Steps.SelectMany(s => s.Marks)))) if (m.Src == 2) _markNpcs.Add(m.Id);
    }
    /// <summary>目标可能对应的 NPC 刷新点，读取游戏时顺便取它们的实时位置。</summary>
    public static IEnumerable<int> NpcIds(IEnumerable<Raw> raw) => raw.SelectMany(r => r.List == 0 ? _npcs.GetValueOrDefault(r.Target) ?? (IEnumerable<int>)Array.Empty<int>() : r.List == 1 ? new[] { (int)r.Target } : Array.Empty<int>()).Concat(_markNpcs);

    public List<QuestTarget> Targets { get; private set; } = new(); public QuestRoute? Route { get; private set; } public int Unknown { get; private set; }
    public List<QuestEntry> Entries { get; private set; } = new(); /* 有还没接的悬赏的 NPC */ public HashSet<int> Offers { get; private set; } = new(); /* 是否已经读到任务状态 */ public bool Ready { get; private set; }
    /// <summary>选任务时用这个值表示不指引。</summary>
    public const string Off = "-";
    static readonly Lazy<Task<PathGraph>> _graph = new(() => Task.Run(() => { var g = PathGraph.Load(MapData.Open("path.bin")); g.LoadWidths(MapData.Open("path.wid")); return g; }));
    int _busy, _gen; GateRule[]? _rules; DateTime _next, _choose; string _sig = ""; volatile string _last = "";

    public void Clear() { Targets = new(); Entries = new(); Offers = new(); Ready = false; Interlocked.Increment(ref _gen); _plan = _shown = null; Route = null; _sig = _last = ""; _rules = null; }
    /// <summary>更新任务和目标；没读到任务状态时沿用上一次。进行中的任务用游戏地图上的标记，当前步骤没有标记时用游戏维护的目标表。</summary>
    public void SetTargets(List<Raw>? raw, Gates.State gate, Dictionary<int, (double X, double Y, double Z)> live, double px, double pz, bool showNew)
    {
        if (raw == null || gate.Quests is not { } st) return; int bad = 0; var all = new List<QuestTarget>(); var list = new List<QuestEntry>(); double D((double X, double Y, double Z) p) => (p.X - px) * (p.X - px) + (p.Z - pz) * (p.Z - pz);
        (double X, double Y, double Z, bool Live)? At(IEnumerable<int> ids) { var a = ids.ToList(); var h = a.Where(live.ContainsKey).Select(i => live[i]).OrderBy(D).ToList(); if (h.Count > 0) return (h[0].X, h[0].Y, h[0].Z, true); h = a.Where(_pos.ContainsKey).Select(i => _pos[i]).OrderBy(D).ToList(); return h.Count > 0 ? (h[0].X, h[0].Y, h[0].Z, false) : null; }
        QuestTarget? FromRaw(Raw t, QuestKind k, string quest, string title) { if (At(t.List == 0 ? _npcs.GetValueOrDefault(t.Target) ?? new() : new List<int> { (int)t.Target }) is { } p) return new($"{t.List}:{t.Target}", k, p.X, p.Y, p.Z, p.Live || t.List == 2, quest, title); bad++; return null; }
        // 和游戏地图一样：标了“只在对象出现时显示”的，附近看不到那个 NPC 就不显示；离得远、还没加载时只看任务条件
        bool There(Marker m) => !m.Only || m.Src != 2 || live.ContainsKey(m.Id) || D((m.X, m.Y, m.Z)) > 60 * 60; bool Shown(Marker m) => Gates.Pass(m.Conds, gate) == true && There(m);
        foreach (var d in _defs)
        {
            var id = d.Id.ToString(); long s = st.GetValueOrDefault(d.State);
            if (s == 1)
            {
                var ts = new List<QuestTarget>(); var title = d.Title == "" ? "没有名称的任务" : d.Title; void Add(QuestTarget? t) { if (t != null && !ts.Exists(o => Math.Abs(o.X - t.X) + Math.Abs(o.Z - t.Z) < 3)) ts.Add(t); }
                void Mark(Marker m) { if (m.Src == 0) Add(new($"p:{m.X:0},{m.Z:0}", QuestKind.Objective, m.X, m.Y, m.Z, true, id, title)); else if (At(new[] { m.Id }) is { } p) Add(new($"{m.Src}:{m.Id}", QuestKind.Objective, p.X, p.Y, p.Z, p.Live || m.Src == 1, id, title)); }
                foreach (var step in d.Steps.Where(x => st.GetValueOrDefault(x.State) == 1)) { int n = ts.Count; foreach (var m in step.Marks) if (Gates.Pass(m.Conds, gate) != false && There(m)) Mark(m); if (ts.Count == n && step.Marks.Length == 0) foreach (var t in raw.Where(t => t.Handle == step.Id && t.Type != 0)) Add(FromRaw(t, QuestKind.Objective, id, title)); }
                foreach (var m in d.Marks) if (m.Conds.Length > 0 && Shown(m)) Mark(m);
                if (d.Title == "" && ts.Count == 0) continue; list.Add(new(id, title, false, ts)); all.AddRange(ts);
            }
            else if (s == 0 && showNew && d.Title != "" && (d.Marks.Length == 0 || d.Marks.Any(Shown)) && raw.Where(t => t.Handle == d.Id && t.Type == 0).Select(t => FromRaw(t, QuestKind.New, id, d.Title)).OfType<QuestTarget>().DistinctBy(t => t.Key).ToList() is { Count: > 0 } ns) { list.Add(new(id, d.Title, true, ns)); all.AddRange(ns); }
        }
        var of = new HashSet<int>(raw.Where(t => t.List == 1 && t.Type == 0 && MapData.BountyIds.Contains((int)t.Target)).Select(t => (int)t.Target)); Offers = of;
        if (showNew) foreach (var t in raw.Where(t => t.Type == 0 && !(t.List == 1 && of.Contains((int)t.Target)) && _defs.All(d => d.Id != t.Handle)).DistinctBy(t => (t.List, t.Target))) if (all.All(o => o.Key != $"{t.List}:{t.Target}") && FromRaw(t, QuestKind.New, "", "") is { } o2) all.Add(o2);
        Targets = all; Unknown = bad; Ready = true; Entries = list.OrderBy(e => e.New).ThenBy(e => e.Targets.Count == 0).ThenBy(e => e.Targets.Select(t => D((t.X, t.Y, t.Z))).DefaultIfEmpty(0).Min()).ToList();
    }
    public static IEnumerable<PathGraph.P3> AllMarks() => _defs.SelectMany(d => d.Marks.Concat(d.Steps.SelectMany(s => s.Marks))).Where(m => m.X != 0 || m.Z != 0).Select(m => new PathGraph.P3((float)m.X, (float)m.Y, (float)m.Z)).DistinctBy(p => ((int)p.X, (int)p.Z));
    /// <summary>开发用：从一个位置出发，去每个任务标记各算一次路线。</summary>
    public static string RouteTest(PathGraph g, PathGraph.P3 me)
    {
        var sb = new System.Text.StringBuilder(); int n = 0, ok = 0; var seen = new HashSet<(int, int, int)>(); foreach (var d in _defs) foreach (var m in d.Marks.Concat(d.Steps.SelectMany(s => s.Marks)))
        {
            if (m.X == 0 && m.Z == 0 || !seen.Add(((int)m.X, (int)m.Y, (int)m.Z))) continue; n++; var sw = System.Diagnostics.Stopwatch.StartNew(); var l = g.Find(me, new((float)m.X, (float)m.Y, (float)m.Z), out double len); if (l != null) ok++;
            double air = Math.Sqrt(Math.Pow(m.X - me.X, 2) + Math.Pow(m.Z - me.Z, 2));
            sb.AppendLine($"{(l == null ? "没有路线" : $"{len:0} 米")} 直线 {air:0} {sw.ElapsedMilliseconds}ms {m.X:0},{m.Y:0},{m.Z:0} {d.Title}" + (l == null ? "" : " " + string.Join(" ", l.GroupBy(x => x.Kind).Select(k => $"{k.Key}={k.Count()}"))));
        }
        return $"任务标记 {n}，有路线 {ok}\n" + sb;
    }
    /// <summary>开发用：把前几个有地点的任务当成进行中，没开游戏时也能检查面板。</summary>
    public static Dictionary<long, long> Sample(int n) { var q = new Dictionary<long, long>(); foreach (var (d, st) in _defs.Where(d => d.Title != "").Select(d => (d, d.Steps.FirstOrDefault(s => s.Marks.Any(m => m.Src == 0 && m.X != 0 && m.Conds.Length == 0 && Math.Abs(m.X) < 600)))).Where(e => e.Item2 != null).Take(n)) { q[d.State] = 1; q[st!.State] = 1; } return q; }
    /// <summary>开发用：模拟每个可接任务从不满足条件、可接、已接到完成，以及悬赏接取前后，检查图标是否跟着变。</summary>
    public static string AcceptTest()
    {
        var sb = new System.Text.StringBuilder(); int bad = 0; void T(string n, bool ok) { if (!ok) bad++; sb.AppendLine((ok ? "通过 " : "失败 ") + n); }
        foreach (var d in _defs.Where(d => d.Title != "" && d.Marks.Any(m => m.Src == 2)))
        {
            var m = d.Marks.First(m => m.Src == 2); var raw = new List<Raw> { new(1, m.Id, 0, d.Id) }; var live = new Dictionary<int, (double X, double Y, double Z)> { [m.Id] = (m.X, m.Y, m.Z) }; var q = new Dictionary<long, long>(); foreach (var c in m.Conds.Where(c => c.Id > 0)) q[c.Id] = c.Invert ? c.State + 1 : c.State; q[d.State] = 0; var g = new QuestGuide();
            (bool New, bool On) Run(long state, bool near = true) { q[d.State] = state; g.SetTargets(state == 0 ? raw : new(), new Gates.State { Quests = q }, near ? live : new(), m.X, m.Z, true); return (g.Targets.Exists(t => t.Kind == QuestKind.New), g.Entries.Exists(e => e.Id == d.Id.ToString() && !e.New)); }
            bool startable = Gates.Pass(m.Conds, new() { Quests = q }) == true; if (startable) { T($"{d.Title} 可接时显示“接”", Run(0).New); T($"{d.Title} NPC 不在场时不显示", d.Marks.Any(k => !k.Only || k.Src != 2) || !Run(0, false).New); } T($"{d.Title} 接了以后变成进行中，不再显示“接”", Run(1) is { New: false, On: true }); T($"{d.Title} 完成后都不显示", Run(2) is { New: false, On: false });
            foreach (var c in m.Conds.Where(c => c.Id > 0 && c.Id != d.State && !c.Invert && startable).Take(1)) { q[c.Id] = c.State == 0 ? 1 : 0; T($"{d.Title} 前置条件没满足时不显示", !Run(0).New); }
        }
        int b = MapData.BountyIds.First(); var gd = new QuestGuide(); var st = new Gates.State { Quests = new() }; gd.SetTargets(new() { new(1, b, 0, 5) }, st, new(), 0, 0, true); T("有悬赏可接时标在悬赏图标上，不另画“接”", gd.Offers.Contains(b) && gd.Targets.Count == 0); gd.SetTargets(new(), st, new(), 0, 0, true); T("悬赏接完后标记消失", gd.Offers.Count == 0); return $"失败 {bad}\n" + sb;
    }
    /// <summary>把路线接到人现在的位置：去掉走过的部分，走偏时从人身上连回路线。at 是上次走到的那一段，off 是离路线多远。</summary>
    public static QuestRoute Follow(QuestRoute r, ref int at, double x, double y, double z, out double off)
    {
        off = double.MaxValue; if (r.Legs is not { Count: > 0 } l) return r; at = Math.Clamp(at, 0, l.Count - 1); var me = new PathGraph.P3((float)x, (float)y, (float)z); int i0 = at; double Len(int i) => l[i].Kind == PathGraph.Kind.Teleport ? 1e9 : Dist(l[i].A, l[i].B); for (double back = 0; i0 > 0 && back < 30;) back += Len(--i0);
        double best = double.MaxValue, ahead = 0; int bi = at; PathGraph.P3 bp = l[at].A; double bt = 0;
        for (int i = i0; i < l.Count && ahead < 40; i++)
        {
            var (a, b, k) = l[i]; if (k == PathGraph.Kind.Teleport) { if (i < at) continue; break; } double dx = b.X - a.X, dz = b.Z - a.Z, dy = k > PathGraph.Kind.Step ? b.Y - a.Y : 0, n = dx * dx + dy * dy + dz * dz, t = n < 1e-9 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy + (z - a.Z) * dz) / n, 0, 1);
            var p = new PathGraph.P3((float)(a.X + dx * t), (float)(a.Y + (b.Y - a.Y) * t), (float)(a.Z + dz * t)); double d = Math.Sqrt((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)) + Math.Max(0, Math.Abs(p.Y - y) - 1.2), sc = d + Math.Max(0, ahead) * .02; if (i >= at) ahead += Len(i); if (sc < best) { best = sc; off = d; bi = i; bp = p; bt = t; }
        }
        at = bi; var c = new List<PathGraph.Leg>(l.Count - bi + 1); var (ca, cb, ck) = l[bi]; bool walk = ck <= PathGraph.Kind.Step;
        if (!walk) { if (bt < .15 && Dist(me, ca) > .5) { c.Add(new(me, ca, PathGraph.Kind.Walk)); c.Add(l[bi]); } else c.Add(new(me, cb, ck)); } else if (off < 1.2) c.Add(new(me, cb, PathGraph.Kind.Walk)); else { c.Add(new(me, bp, PathGraph.Kind.Walk)); c.Add(new(bp, cb, ck)); }
        for (int i = bi + 1; i < l.Count; i++) c.Add(l[i]); double len = 0; foreach (var g in c) if (g.Kind != PathGraph.Kind.Teleport) len += Dist(g.A, g.B); return r with { Legs = c, Length = len };
    }
    static double Dist(PathGraph.P3 a, PathGraph.P3 b) => Math.Sqrt((a.X - b.X) * (double)(a.X - b.X) + (a.Y - b.Y) * (double)(a.Y - b.Y) + (a.Z - b.Z) * (double)(a.Z - b.Z));
    /// <summary>后台算出的完整路线；画在地图上的 Route 每次都由它接到人的当前位置。</summary>
    sealed record Plan(int Gen, string Sig, QuestRoute Route, double X, double Z); Plan? _plan, _shown; int _at;
    /// <summary>每次读到位置都调用：立刻把路线接到人身上；走偏、目标或门的状态变了才在后台重算。</summary>
    public void Update(double x, double y, double z, string pick, Gates.State gate)
    {
        if (Targets.Count == 0 || pick == Off || pick != "" && Entries.Any(e => e.Id == pick && e.Targets.Count == 0)) { Interlocked.Increment(ref _gen); _plan = _shown = null; Route = null; _sig = _last = ""; return; } // 不指引，或选了没有标出地点的任务
        if (gate.Quests != null || gate.Live.Count > 0) _rules = Gates.Rules(gate); var rules = _rules; // 每次完整扫描后更新，平时沿用
        var sig = pick + "|" + (rules == null ? "" : string.Join(",", rules.Select((r, i) => r.Fwd + r.Back == "" ? "" : i + r.Fwd + r.Back))) + "|" + string.Join(";", Targets.Select(t => $"{t.Key},{t.X / 4:0},{t.Z / 4:0}")); var now = DateTime.UtcNow;
        var plan = Volatile.Read(ref _plan); if (plan != null && plan.Gen != Volatile.Read(ref _gen)) plan = null; if (!ReferenceEquals(plan, _shown)) { _shown = plan; _at = 0; }
        double off = 0; if (plan != null && Targets.Find(t => t.Key == plan.Route.Target.Key) is { } tg)
        {
            var r = plan.Route with { Target = tg }; if (r.Legs == null) { Route = r with { Length = Math.Sqrt((tg.X - x) * (tg.X - x) + (tg.Z - z) * (tg.Z - z)) }; off = Math.Abs(x - plan.X) + Math.Abs(z - plan.Z) > 4 ? 9 : 0; }
            else { Route = Follow(r, ref _at, x, y, z, out off); if (off > 25) Route = r with { Legs = null, Length = Math.Sqrt((tg.X - x) * (tg.X - x) + (tg.Z - z) * (tg.Z - z)) }; } // 传送、复活后离得太远，等新路线算好
        }
        else { plan = null; Straight(x, z, pick); }
        bool all = sig != _sig || plan == null || now > _choose; if (!all && off < 2.5 || now < _next && sig == _sig || Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
        int gen = Volatile.Read(ref _gen); _sig = sig; _next = now.AddMilliseconds(400); if (all) _choose = now.AddSeconds(15); var list = Targets; var cur = _last;
        Task.Run(async () =>
        {
            try
            {
                var g = await _graph.Value; var me = new PathGraph.P3((float)x, (float)y, (float)z); QuestRoute To(QuestTarget t) { var l = g.Find(me, new((float)t.X, (float)t.Y, (float)t.Z), rules, out double len, out var bl); return new(t, l, l == null ? Math.Sqrt((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z)) : len, bl); }
                var cand = pick == "" ? new() : list.Where(t => t.Quest == pick || t.Key == pick).ToList(); if (cand.Count == 0 && !all) cand = list.Where(t => t.Key == cur).ToList();
                if (cand.Count == 0) { var order = list.Where(t => t.Kind != QuestKind.New).ToList(); cand = (order.Count > 0 ? order : list).OrderBy(t => (t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z)).Take(6).ToList(); }
                // 差不多远时沿用现在的目标，免得来回换
                var best = cand.Select(To).OrderBy(r => r.Legs == null).ThenBy(r => r.Blocks.Count > 0).ThenBy(r => r.Length - (r.Target.Key == cur ? 15 : 0)).First(); if (gen != Volatile.Read(ref _gen)) return; Volatile.Write(ref _plan, new(gen, sig, best, x, z)); _last = best.Target.Key; Runs++;
            }
            catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException or TaskCanceledException) { Interlocked.Increment(ref _gen); }
            finally { Volatile.Write(ref _busy, 0); }
        });
    }
    /// <summary>重算过几次，开发时用。</summary>
    public int Runs;
    /// <summary>开发用：按每秒 30 次读取模拟走路，看路线起点是不是一直在人身上。每个走法跑 seconds 秒。</summary>
    public static string FollowTest(PathGraph g, PathGraph.P3 from, PathGraph.P3 to, double seconds)
    {
        var sb = new System.Text.StringBuilder(); foreach (var (name, side, wander) in new[] { ("沿路线走", 0.0, false), ("左右偏 2 米走", 2.0, false), ("乱走", 0.0, true) })
        {
            var full = g.Find(from, to, out _); if (full == null) { sb.AppendLine("没有路线"); continue; } var q = new QuestGuide(); q.Targets = new() { new("t", QuestKind.Objective, to.X, to.Y, to.Z, true) }; var w = System.Diagnostics.Stopwatch.StartNew(); double run = 0, worst = 0, slow = 0, jump = 0, first = -1; int n = 0, miss = 0; var at = from; double seg = 0; int i = 0; double last = -1; int runs = 0;
            while (w.Elapsed.TotalSeconds < seconds)
            {
                double step = 6 * .033; run += step; if (wander) { double an = Math.Floor(run / 6) * 2.1; at = new((float)(at.X + Math.Sin(an) * step), at.Y, (float)(at.Z + Math.Cos(an) * step)); var gp = at; if (g.Locate(at.X, at.Y, at.Z, 6, out gp) >= 0) at = gp; }
                else { seg += step; while (i < full.Count - 1 && seg > Dist(full[i].A, full[i].B)) { seg -= Dist(full[i].A, full[i].B); i++; } var (a, b, _) = full[i]; double L = Math.Max(.01, Dist(a, b)), t = Math.Min(1, seg / L), s = Math.Sin(run / 5) * side; at = new((float)(a.X + (b.X - a.X) * t - (b.Z - a.Z) / L * s), (float)(a.Y + (b.Y - a.Y) * t), (float)(a.Z + (b.Z - a.Z) * t + (b.X - a.X) / L * s)); }
                double t0 = w.Elapsed.TotalMilliseconds; q.Update(at.X, at.Y, at.Z, "", new Gates.State()); slow = Math.Max(slow, w.Elapsed.TotalMilliseconds - t0);
                if (q.Route?.Legs is { } l) { if (first < 0) first = w.Elapsed.TotalSeconds; n++; worst = Math.Max(worst, Dist(l[0].A, at)); if (last >= 0 && runs == q.Runs) jump = Math.Max(jump, Math.Abs(q.Route.Length - last)); last = q.Route.Length; runs = q.Runs; } else if (first >= 0) miss++; Thread.Sleep(33);
            }
            sb.AppendLine($"{name}：{first:0.0} 秒后出现路线，之后 {n} 次都画出，缺 {miss} 次；线头离人最远 {worst:0.00} 米；每次最慢 {slow:0.0} ms；重算 {q.Runs} 次；两次之间路程最多变 {jump:0.0} 米；剩 {last:0} 米");
        }
        return sb.ToString();
    }
    /// <summary>选出要指向的目标：玩家选了任务就用那个任务里最近的，否则用所有任务里最近的。路线还没算好时先给方向和直线距离。</summary>
    void Straight(double x, double z, string pick)
    {
        double D(QuestTarget t) => Math.Sqrt((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z));
        var cand = pick == "" ? new() : Targets.Where(t => t.Quest == pick || t.Key == pick).ToList(); if (cand.Count == 0) { cand = Targets.Where(t => t.Kind != QuestKind.New).ToList(); if (cand.Count == 0) cand = Targets; }
        var best = cand.MinBy(D)!; if (cand.Find(t => t.Key == _last) is { } cur && D(cur) < D(best) + 8) best = cur; // 两个目标差不多远时不来回换
        _last = best.Key; Route = new(best, null, D(best), new());
    }
}
