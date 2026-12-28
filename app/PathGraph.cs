using System; using System.Collections.Generic; using System.IO; using System.IO.Compression; using System.Linq;
namespace WickedMap;

/// <summary>由游戏自带的可行走多边形组成的路线图。开发时用 --graph 生成 path.bin，运行时只读取并寻路。</summary>
public sealed class PathGraph
{
    public enum Kind : byte { Walk, Step, Drop, Ladder, Climb, Teleport, Bridge, Pass }
    public readonly record struct P3(float X, float Y, float Z);
    /// <summary>多边形之间的连接。Pass 也是步行，但只在 A、B 两点之间核对过；步行时 A、B 是共用边的两端；其他类型时 A 是出发点，B 是到达点。</summary>
    public readonly record struct Edge(int To, Kind Kind, P3 A, P3 B, float Cost);
    /// <summary>路线上的一段；Walk 为 false 时表示要跳下、攀爬或传送。</summary>
    public readonly record struct Leg(P3 A, P3 B, Kind Kind);
    /// <summary>路线上过不去的地方。</summary>
    public readonly record struct Block(double X, double Y, double Z, string Why, long Key);
    P3[][] _poly = Array.Empty<P3[]>(); byte[] _area = Array.Empty<byte>(); List<Edge>[] _adj = Array.Empty<List<Edge>>(); readonly Dictionary<long, List<int>> _grid = new(); const double Cell = 8;
    int[] _block = Array.Empty<int>(); public string Info = "";
    /// <summary>诊断用：每个多边形所在的连通块。</summary>
    public int[] Blocks() { var b = new int[_poly.Length]; var rev = new List<int>[_poly.Length]; for (int i = 0; i < b.Length; i++) foreach (var e in _adj[i]) (rev[e.To] ??= new()).Add(i); int c = 0; var st = new Stack<int>(); for (int i = 0; i < b.Length; i++) { if (b[i] != 0) continue; b[i] = ++c; st.Push(i); while (st.TryPop(out int n)) { foreach (var e in _adj[n]) if (b[e.To] == 0) { b[e.To] = c; st.Push(e.To); } if (rev[n] != null) foreach (int m in rev[n]) if (b[m] == 0) { b[m] = c; st.Push(m); } } } return b; }
    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
    static double D2(double x, double z, double u, double v) => Math.Sqrt((x - u) * (x - u) + (z - v) * (z - v));
    static double D3(P3 a, P3 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
    static P3 Mix(P3 a, P3 b, double t) => new((float)(a.X + (b.X - a.X) * t), (float)(a.Y + (b.Y - a.Y) * t), (float)(a.Z + (b.Z - a.Z) * t));
    static double Along(P3 a, P3 b, double x, double z) { double dx = b.X - a.X, dz = b.Z - a.Z, l = dx * dx + dz * dz; return l < 1e-9 ? 0 : Math.Clamp(((x - a.X) * dx + (z - a.Z) * dz) / l, 0, 1); }

    void Index()
    {
        for (int i = 0; i < _poly.Length; i++)
        {
            var p = _poly[i]; if (p.Length == 0) continue; int x0 = (int)Math.Floor(p.Min(v => v.X) / Cell), x1 = (int)Math.Floor(p.Max(v => v.X) / Cell), z0 = (int)Math.Floor(p.Min(v => v.Z) / Cell), z1 = (int)Math.Floor(p.Max(v => v.Z) / Cell);
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) { if (!_grid.TryGetValue(Key(x, z), out var l)) _grid[Key(x, z)] = l = new(); l.Add(i); }
        }
    }
    /// <summary>离该位置最近的多边形；高度差加倍计算，避免选到上下层。</summary>
    public int Locate(double x, double y, double z, double max, out P3 at, Func<int, bool>? ok = null)
    {
        int best = -1; double bd = double.MaxValue; at = default; int r = (int)Math.Ceiling(max / Cell), cx = (int)Math.Floor(x / Cell), cz = (int)Math.Floor(z / Cell); var seen = new HashSet<int>();
        for (int gx = cx - r; gx <= cx + r; gx++) for (int gz = cz - r; gz <= cz + r; gz++) if (_grid.TryGetValue(Key(gx, gz), out var l)) foreach (int i in l)
                    {
                        if (!seen.Add(i) || ok != null && !ok(i)) continue; var p = _poly[i]; bool inside = true; int s = 0; double hd = double.MaxValue; P3 hp = default; double wy = 0, ws = 0;
                        for (int k = 0; k < p.Length; k++)
                        {
                            var a = p[k]; var b = p[(k + 1) % p.Length]; double c = (b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X); if (Math.Abs(c) > 1e-7) { int q = Math.Sign(c); if (s == 0) s = q; else if (s != q) inside = false; }
                            var m = Mix(a, b, Along(a, b, x, z)); double d = D2(x, z, m.X, m.Z); if (d < hd) { hd = d; hp = m; } double w = 1 / (D2(x, z, a.X, a.Z) + .05); wy += a.Y * w; ws += w;
                        }
                        if (inside) { hd = 0; hp = new((float)x, (float)(wy / ws), (float)z); }
                        if (hd > max) continue; double t = hd + Math.Abs(hp.Y - y) * 2; if (t < bd) { bd = t; best = i; at = hp; }
                    }
        return best;
    }

    // 每个多边形附近的门等；位置不变，只有规则会变
    int[]?[] _gates = Array.Empty<int[]?>();
    void IndexGates()
    {
        var m = new Dictionary<int, List<int>>(); for (int g = 0; g < Gates.All.Count; g++) { var a = Gates.All[g]; int cx = (int)Math.Floor(a.X / Cell), cz = (int)Math.Floor(a.Z / Cell); for (int x = cx - 1; x <= cx + 1; x++) for (int z = cz - 1; z <= cz + 1; z++) if (_grid.TryGetValue(Key(x, z), out var l)) foreach (int i in l) if (!m.TryGetValue(i, out var o)) m[i] = new() { g }; else if (!o.Contains(g)) o.Add(g); }
        _gates = new int[_poly.Length][]; foreach (var (k, v) in m) _gates[k] = v.ToArray();
    }
    /// <summary>从 a 走到 b 是否穿过关着的门；门边的缺口多半是墙，判定放宽；返回原因，能过则为空。</summary>
    static string Cross(Gates.Gate g, GateRule r, P3 a, P3 b, Kind k = Kind.Walk)
    {
        if (r.Fwd == "" && r.Back == "" || g.Type > Gates.Type.Bridge) return ""; double ax = a.X - g.X, az = a.Z - g.Z, bx = b.X - g.X, bz = b.Z - g.Z, u = ax * g.FX + az * g.FZ, v = bx * g.FX + bz * g.FZ; if (u > 0 == v > 0) return "";
        double t = u / (u - v), side = (ax + (bx - ax) * t) * g.FZ - (az + (bz - az) * t) * g.FX, y = a.Y + (b.Y - a.Y) * t; return Math.Abs(side) > (k is Kind.Step or Kind.Pass ? 3 : g.Type == Gates.Type.Bridge ? 2.5 : 1.8) || Math.Abs(y - g.Y) > 2.5 ? "" : v > 0 ? r.Fwd : r.Back;
    }
    static string Link(Gates.Gate g, GateRule r, P3 a, P3 b, Kind k)
    {
        if (k == Kind.Ladder && g.Type == Gates.Type.Ladder) return Math.Min(D2(a.X, a.Z, g.X, g.Z), D2(b.X, b.Z, g.X, g.Z)) < 4 && g.Y > Math.Min(a.Y, b.Y) - 4 && g.Y < Math.Max(a.Y, b.Y) + 4 ? b.Y > a.Y ? r.Fwd : r.Back : "";
        return k == Kind.Teleport && g.Type == Gates.Type.Teleport && D2(a.X, a.Z, g.X, g.Z) < 4.5 && Math.Abs(a.Y - g.Y) < 5 ? r.Fwd : "";
    }
    /// <summary>走一段连接时遇到的障碍编号，没有则为 -1。</summary>
    int Hit(int poly, GateRule[]? rules, P3 p, P3 a, P3 b, Kind k, out string why)
    {
        why = ""; if (rules != null && _gates[poly] is { } gs) foreach (int g in gs) { why = Cross(Gates.All[g], rules[g], p, a); if (why == "" && k > Kind.Walk) why = k is Kind.Ladder or Kind.Teleport ? Link(Gates.All[g], rules[g], a, b, k) : Cross(Gates.All[g], rules[g], a, b, k); if (why != "") return g; } return -1;
    }
    // 寻路用的编号：_edge0[多边形] 是它第一条连接的编号，_first[连接] 是该连接第一个取样点的编号
    (P3 A, P3 B)[] _tele = Array.Empty<(P3, P3)>(); int[] _edge0 = Array.Empty<int>(), _first = Array.Empty<int>(), _polyOf = Array.Empty<int>(), _edgeOf = Array.Empty<int>(); float[]? _cost; int[]? _prev, _stamp; int _run; List<Edge>? _es; List<int> _ids = new();
    void Number()
    {
        _edge0 = new int[_poly.Length + 1]; for (int i = 0; i < _poly.Length; i++) _edge0[i + 1] = _edge0[i] + _adj[i].Count; int m = _edge0[^1]; _first = new int[m + 1]; _polyOf = new int[m];
        for (int i = 0; i < _poly.Length; i++) for (int k = 0; k < _adj[i].Count; k++) { int e = _edge0[i] + k; var x = _adj[i][k]; _polyOf[e] = i; double l = D3(x.A, x.B); _first[e + 1] = _first[e] + (x.Kind > Kind.Step || l < .8 ? 1 : l < 3 ? 2 : Math.Min(12, 1 + (int)Math.Ceiling(l / 3))); }
        _tele = _adj.SelectMany(l => l).Where(e => e.Kind == Kind.Teleport).Select(e => (e.A, e.B)).Distinct().ToArray(); _edgeOf = new int[_first[m]]; for (int e = 0; e < m; e++) for (int t = _first[e]; t < _first[e + 1]; t++) _edgeOf[t] = e;
    }
    static P3 Sample(Edge e, int t, int n) { if (n == 1) return Mix(e.A, e.B, .5); double l = D3(e.A, e.B), m = Math.Min(.3, l / 4) / l; return Mix(e.A, e.B, m + (1 - 2 * m) * t / (n - 1)); }
    // 选路：优先走宽的路。每条通道的路面宽度由 --widths 按碰撞模型量出，单位 0.25 米，0 表示没有数据
    /// <summary>开发对比用：按旧规则只找最短的路。</summary>
    public static bool Plain; public static double BigDrop = double.TryParse(Environment.GetEnvironmentVariable("WM_DROP"), out var bd) ? bd : 160;
    byte[] _wide = Array.Empty<byte>();
    public void LoadWidths(Stream s) { using var z = new BrotliStream(s, CompressionMode.Decompress); var ms = new MemoryStream(); z.CopyTo(ms); if (ms.Length != _edge0[^1]) throw new InvalidDataException("路宽和路线图不是同一次生成的"); _wide = ms.ToArray(); }
    /// <summary>走在这么宽的路上，一米当几米算。</summary>
    double Rough(int edge) { if (Plain) return 1; if (_wide.Length == 0 || _wide[edge] == 0) return 1.6; double w = _wide[edge] / 4.0; return w >= 5 ? 1 : w >= 3.5 ? 1.15 : w >= 2.5 ? 1.4 : w >= 1.75 ? 2 : w >= 1.2 ? 3.5 : w >= .8 ? 7 : 40; }
    /// <summary>不是平地步行的连接相当于多走多少米：能不爬、不跳就不爬、不跳。</summary>
    static double Extra(Edge e)
    {
        if (Plain) return e.Cost; double m = e.Cost >= Maybe ? Maybe : 0, c = e.Cost - m, dy = e.B.Y - e.A.Y;
        return m + e.Kind switch { Kind.Ladder => 160 + Math.Abs(dy) * 2, Kind.Climb => 240 + Math.Abs(dy) * 4, Kind.Drop => -dy < -.5 ? 200 : Math.Abs(dy) <= .5 ? 60 : -dy <= 1.2 ? 40 : (-dy > 2 ? BigDrop : 160) - dy * 15, Kind.Pass => c + (Math.Abs(dy) > .4 ? 6 : 0), _ => c };
    }
    const double Sometimes = 15; /* 平时能走，只在某一套场景里有东西挡着（例如圣城正门），不算障碍 */ [ThreadStatic] static bool _open;
    const double Maybe = 300; /* 随剧情或建设进度才能通过的连接 */ const double Blocked = 5000; // 有别的路就绕开；没有别的路时仍给出路线并标明障碍

    /// <summary>寻路。返回 null 表示没有找到可行路线。</summary>
    public List<Leg>? Find(P3 from, P3 to, out double length) => Find(from, to, null, out length, out _);
    public List<Leg>? Find(P3 from, P3 to, GateRule[]? rules, out double length, out List<Block> blocks)
    {
        length = 0; blocks = new(); int s = Locate(from.X, from.Y, from.Z, 6, out var sp), g = Locate(to.X, to.Y, to.Z, 8, out var gp); if (s < 0 || g < 0) return null;
        if (_block[s] != _block[g])
        {   // 最近的地面可能是孤立的小块：在附近找与另一端相通的地面
            int g2 = Locate(to.X, to.Y, to.Z, 8, out var gq, i => _block[i] == _block[s]), s2 = Locate(from.X, from.Y, from.Z, 6, out var sq, i => _block[i] == _block[g]); double dg = g2 < 0 ? 1e9 : D3(gq, to), ds = s2 < 0 ? 1e9 : D3(sq, from);
            if (Math.Min(dg, ds) > 8) return null; if (ds <= dg) { s = s2; sp = sq; } else { g = g2; gp = gq; }
        }
        // 每条公共边上取几个点，在同一块凸地面内两点之间走直线；这样算出的路程很接近真正的最短路程
        int N = _first[^1]; var cost = _cost ??= new float[N]; var prev = _prev ??= new int[N]; var stamp = _stamp ??= new int[N]; int run0 = ++_run; const int Start = -1; var q = new PriorityQueue<int, float>();
        // 到目标至少还要走多远：直线距离，或经过某个传送口再走的距离；用来优先往目标方向找
        var gate = _tele; var rest = gate.Select(t => D2(t.B.X, t.B.Z, gp.X, gp.Z)).ToArray(); for (bool more = true; more;) { more = false; for (int i = 0; i < gate.Length; i++) for (int k = 0; k < gate.Length; k++) { double d = D2(gate[i].B.X, gate[i].B.Z, gate[k].A.X, gate[k].A.Z) + 12 + rest[k]; if (d < rest[i] - .01) { rest[i] = d; more = true; } } }
        var use = Enumerable.Range(0, gate.Length).Where(i => rest[i] < D2(gate[i].A.X, gate[i].A.Z, gp.X, gp.Z)).ToArray(); double Left(P3 p) { double d = D2(p.X, p.Z, gp.X, gp.Z); foreach (int i in use) { double x = p.X - gate[i].A.X, z = p.Z - gate[i].A.Z, m = d - 12 - rest[i]; if (m > 0 && x * x + z * z < m * m) d = 12 + rest[i] + Math.Sqrt(x * x + z * z); } return d; }
        double bestEnd = double.MaxValue; int endAt = -2;
        void From(int poly, P3 p, double c0, int id)
        {
            if (poly == g) { double c = c0 + D3(p, gp) + (Hit(g, rules, p, gp, gp, Kind.Walk, out _) >= 0 ? Blocked : 0); if (c < bestEnd) { bestEnd = c; endAt = id; } }
            double w = _area[poly] == 15 ? 5 : 1; var l = _adj[poly];
            for (int k = 0; k < l.Count; k++)
            {
                var e = l[k]; int b = _first[_edge0[poly] + k], m = _first[_edge0[poly] + k + 1] - b; bool walk = e.Kind <= Kind.Step; double rough = walk || e.Kind == Kind.Pass ? Rough(_edge0[poly] + k) : 1.6, extra = Extra(e) + (e.Kind == Kind.Pass ? D3(e.A, e.B) * (rough - 1) : 0);
                for (int t = 0; t < m; t++)
                {
                    int to = b + t; if (stamp[to] == -run0) continue; bool old = stamp[to] == run0; var at = walk ? Sample(e, t, m) : e.B; var a = walk ? at : e.A; double far = D3(p, a), c = c0 + far * w * rough * (Math.Abs(p.Y - a.Y) > far * .65 ? 1.6 : 1) + extra + (walk && m >= 4 && (t == 0 || t == m - 1) ? 1 : 0); if (old && cost[to] <= c || c >= bestEnd) continue; if (Hit(poly, rules, p, a, at, e.Kind, out _) >= 0) { c += Blocked; if (old && cost[to] <= c || c >= bestEnd) continue; }
                    stamp[to] = run0; cost[to] = (float)c; prev[to] = id; q.Enqueue(to, (float)(c + Left(at)));
                }
            }
        }
        (int Poly, Edge E, P3 At) Node(int id) { int e = _edgeOf[id], p = _polyOf[e]; var x = _adj[p][e - _edge0[p]]; return (p, x, x.Kind <= Kind.Step ? Sample(x, id - _first[e], _first[e + 1] - _first[e]) : x.B); }
        lock (_cost)
        {
            From(s, sp, 0, Start); (double D, int Id, P3 P) near = (double.MaxValue, -2, default);
            while (q.TryDequeue(out int id, out float c)) { if (c >= bestEnd) break; if (stamp[id] == -run0) continue; stamp[id] = -run0; var x = Node(id); if (endAt == -2) { double d = D3(x.At, to); if (d < near.D) near = (d, id, x.At); } From(x.E.To, x.At, cost[id], id); }
            if (endAt == -2) { if (near.D > 8) return null; endAt = near.Id; gp = near.P; } // 目标那一小块上不去：带到旁边最近的地方
            var es = new List<Edge>(); for (int id = endAt; id != Start; id = prev[id]) es.Add(Node(id).E); es.Reverse(); _es = es; _ids = new(); for (int id = endAt; id != Start; id = prev[id]) _ids.Add(id);
        }
        var r = new List<Leg>(); var cur = sp; var run = new List<Edge>();
        void Flush(P3 end) { foreach (var x in Pull(cur, end, run)) { r.Add(new(cur, x, Kind.Walk)); cur = x; } run.Clear(); }
        foreach (var e in _es!) if (e.Cost >= Maybe && blocks.Count == 0) blocks.Add(new(e.A.X, e.A.Y, e.A.Z, "这里可能要等剧情或建设完成后才通", 0));
        foreach (var e in _es!) if (e.Kind <= Kind.Step) run.Add(e); else { Flush(e.A); r.Add(new(e.A, e.B, e.Kind == Kind.Pass ? Kind.Walk : e.Kind)); cur = e.B; }
        Flush(gp); foreach (var l in r) if (l.Kind != Kind.Teleport) length += D3(l.A, l.B);
        // 最终路线上还关着的门
        if (rules != null) { var used = new HashSet<int>(); foreach (var l in r) for (int j = 0; j < rules.Length; j++) if (!used.Contains(j) && (l.Kind is Kind.Ladder or Kind.Teleport ? Link(Gates.All[j], rules[j], l.A, l.B, l.Kind) : Cross(Gates.All[j], rules[j], l.A, l.B, l.Kind)) is { Length: > 0 } why) { used.Add(j); blocks.Add(new(Gates.All[j].X, Gates.All[j].Y, Gates.All[j].Z, why, why.Contains("钥匙") ? Gates.All[j].Key : 0)); } }
        return r;
    }
    /// <summary>把穿过一串公共边的路线拉直（漏斗算法）。</summary>
    static List<P3> Pull(P3 a, P3 b, List<Edge> ps)
    {
        var o = new List<P3>(); var L = new List<P3>(); var R = new List<P3>(); var c = a;
        foreach (var e in ps) { var l = e.A; var r = e.B; var m = Mix(l, r, .5); double wide = D3(l, r), keep = wide < .01 ? .3 : Math.Clamp(wide * .3, .3 * Math.Min(1, wide), 1.2) / wide; var ls = Mix(l, r, keep); var rs = Mix(r, l, keep); L.Add(ls); R.Add(rs); }
        L.Add(b); R.Add(b); double A(P3 p, P3 q, P3 r) => (q.X - p.X) * (double)(r.Z - p.Z) - (q.Z - p.Z) * (double)(r.X - p.X);
        P3 ap = a, lf = a, rt = a; int li = -1, ri = -1; int guard = 0;
        for (int i = 0; i < L.Count && guard++ < 200000; i++)
        {
            var l = L[i]; var r = R[i];
            if (A(ap, rt, r) >= 0) { if (rt == ap || A(ap, lf, r) < 0) { rt = r; ri = i; } else { o.Add(lf); ap = lf; i = li; lf = rt = ap; ri = li; continue; } }
            if (A(ap, lf, l) <= 0) { if (lf == ap || A(ap, rt, l) > 0) { lf = l; li = i; } else { o.Add(rt); ap = rt; i = ri; lf = rt = ap; li = ri; continue; } }
        }
        o.Add(b); return o;
    }

    /// <summary>开发用：量出每条通道处的路面宽度（四个方向里最窄的一个，最多 8 米）。</summary>
    public string Compare(IEnumerable<(P3 A, P3 B)> trips)
    {
        var sb = new System.Text.StringBuilder(); var sum = new double[2, 8]; int n = 0, none = 0; double slow = 0; foreach (var (a, b) in trips)
        {
            string line = $"{a.X:0},{a.Y:0},{a.Z:0} → {b.X:0},{b.Y:0},{b.Z:0}"; var rs = new List<Leg>?[2]; var t = new double[2, 8]; for (int v = 0; v < 2; v++)
            {
                Plain = v == 0; var sw = System.Diagnostics.Stopwatch.StartNew(); rs[v] = Find(a, b, out double len); if (v == 1) slow = Math.Max(slow, sw.Elapsed.TotalMilliseconds); if (rs[v] == null) continue; t[v, 0] = len; foreach (var l in rs[v]!) if (l.Kind is Kind.Ladder or Kind.Climb or Kind.Drop) t[v, l.Kind == Kind.Ladder ? 1 : l.Kind == Kind.Climb ? 2 : l.A.Y - l.B.Y > 1.2 ? 4 : 3]++;
                double nar = 0; foreach (int id in _ids) if (_edgeOf[id] is var x && _wide.Length > 0 && _adj[_polyOf[x]][x - _edge0[_polyOf[x]]].Kind <= Kind.Step) { if (_wide[x] is > 0 and < 7) nar++; if (_wide[x] == 0) t[v, 7]++; } t[v, 5] = nar; t[v, 6] = _ids.Count;
            }
            Plain = false; if (rs[0] == null || rs[1] == null) { none++; sb.AppendLine(line + " 没有路线"); continue; } n++; for (int v = 0; v < 2; v++) { for (int k = 0; k < 8; k++) sum[v, k] += t[v, k]; line += $" | {t[v, 0]:0} 米 梯{t[v, 1]} 爬{t[v, 2]} 小跳{t[v, 3]} 大跳{t[v, 4]} 窄{t[v, 5]}/{t[v, 6]}"; } sb.AppendLine(line);
        }
        string S(int v) => $"路程 {sum[v, 0] / n:0} 米，梯子 {sum[v, 1]}，攀爬 {sum[v, 2]}，小落差 {sum[v, 3]}，跳下 {sum[v, 4]}，窄处 {sum[v, 5]}/{sum[v, 6]}，没有宽度数据 {sum[v, 7]}"; return $"路线 {n}，没有 {none}，最慢 {slow:0} ms\n旧：{S(0)}\n新：{S(1)}\n" + sb;
    }
    public string Widths(Collision C, string dst)
    {
        int n = _edge0[^1]; var o = new byte[n]; var memo = new System.Collections.Concurrent.ConcurrentDictionary<(int, int, int), byte>();
        byte At(P3 p)
        {
            return memo.GetOrAdd(((int)Math.Floor(p.X * 2), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z * 2)), _ =>
            {
                double g = C.Ground(p.X, p.Y, p.Z, .8, 1.4); if (double.IsNaN(g)) return 0; double best = 8;
                for (int k = 0; k < 4 && best > .3; k++)
                {
                    double u = Math.Sin(k * Math.PI / 4), v = Math.Cos(k * Math.PI / 4), sum = 0; foreach (int sg in new[] { 1, -1 })
                    {
                        double y = g; const double S = .4; P3 q = new(p.X, (float)y, p.Z); for (int i = 1; i <= 10; i++)
                        {
                            double x = p.X + u * sg * S * i, z = p.Z + v * sg * S * i, h = C.Ground(x, y, z, .55, .6); P3 b = new((float)x, double.IsNaN(h) ? q.Y : (float)h, (float)z), a1 = new(q.X, q.Y + .95f, q.Z), b1 = new(b.X, b.Y + .95f, b.Z); double t = C.Ray(a1, b1);
                            if (t <= 1) { sum += S * t; break; } if (double.IsNaN(h)) { sum += S * .5; break; } if (!C.Clear(new(q.X, q.Y + 1.5f, q.Z), new(b.X, b.Y + 1.5f, b.Z))) { sum += S * .5; break; } sum += S; q = b; y = h;
                        }
                    }
                    best = Math.Min(best, sum);
                }
                return (byte)Math.Clamp((int)Math.Round(best * 4), 1, 32);
            });
        }
        System.Threading.Tasks.Parallel.For(0, _poly.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i => { Collision.Skip = true; for (int k = 0; k < _adj[i].Count; k++) { var e = _adj[i][k]; if (e.Kind is Kind.Walk or Kind.Step or Kind.Pass) o[_edge0[i] + k] = At(Mix(e.A, e.B, .5)); } Collision.Skip = false; });
        using (var f = File.Create(dst)) using (var z = new BrotliStream(f, CompressionLevel.SmallestSize)) z.Write(o);
        var hist = new int[9]; foreach (byte b in o) hist[Math.Min(8, b / 4)]++; return $"通道 {n}，量了 {memo.Count} 处；宽度（米）" + string.Join(" ", hist.Select((c, i) => $"{i}:{c}")) + $"；没有数据 {o.Count(b => b == 0)}；文件 {new FileInfo(dst).Length / 1024} KB";
    }
    /// <summary>开发用：读路线图，旁边有同名的 .wid 路宽文件时一起读。</summary>
    public static PathGraph Open(string path) { PathGraph g; using (var f = File.OpenRead(path)) g = Load(f); var w = Path.ChangeExtension(path, ".wid"); if (File.Exists(w)) using (var f = File.OpenRead(w)) g.LoadWidths(f); return g; }
    public static PathGraph Load(Stream st)
    {
        // 文件由几列组成，坐标以 1/32 米为单位存差值；普通步行连接只存一个方向
        var ms = new MemoryStream(); using (var z = new BrotliStream(st, CompressionMode.Decompress)) z.CopyTo(ms); var buf = ms.GetBuffer(); var pos = new int[9]; int o = 36; for (int i = 0; i < 9; i++) { pos[i] = o; o += BitConverter.ToInt32(buf, i * 4); } var g = new PathGraph();
        int U(int c) { int v = 0, sh = 0, b; do { b = buf[pos[c]++]; v |= (b & 127) << sh; sh += 7; } while (b > 127); return v; } int D(int c) { int v = U(c); return v >> 1 ^ -(v & 1); }
        int n = U(0); g._poly = new P3[n][]; g._area = new byte[n]; g._adj = new List<Edge>[n]; int px = 0, py = 0, pz = 0; var org = new (int X, int Y, int Z)[n];
        for (int i = 0; i < n; i++) { g._area[i] = (byte)U(0); var p = g._poly[i] = new P3[U(0)]; int x = px, y = py, z = pz; for (int k = 0; k < p.Length; k++) { x += D(1); y += D(2); z += D(3); p[k] = new(x / 32f, y / 32f, z / 32f); if (k == 0) { org[i] = (px, py, pz) = (x, y, z); } } g._adj[i] = new(); }
        for (int i = 0; i < n; i++) for (int m = U(4); m > 0; m--)
            {
                int to = i + D(5); var kind = (Kind)U(4); bool two = ((int)kind & 16) != 0; kind = (Kind)((int)kind & 15); float cost = kind == Kind.Walk ? 0 : U(8) / 16f; var (x, y, z) = org[i]; var A = new P3((x += D(6)) / 32f, (y += D(7)) / 32f, (z += D(6)) / 32f); var B = new P3((x + D(6)) / 32f, (y + D(7)) / 32f, (z + D(6)) / 32f);
                g._adj[i].Add(new(to, kind, A, B, cost)); if (two) g._adj[to].Add(new(i, kind, B, A, cost));
            }
        var sw = System.Diagnostics.Stopwatch.StartNew(); g.Index(); g._block = g.Blocks(); g.IndexGates(); g.Number(); g.Info = $"索引 {sw.ElapsedMilliseconds} ms，格 {g._grid.Count}"; return g;
    }

    // ---- 以下只在开发时使用 ----
    /// <summary>从起点出发能走到的点占多少，按区域统计。</summary>
    public string Reach(P3 from)
    {
        int s = Locate(from.X, from.Y, from.Z, 6, out _); var ok = new bool[_poly.Length]; var st = new Stack<int>(); ok[s] = true; st.Push(s); while (st.TryPop(out int i)) foreach (var e in _adj[i]) if (!ok[e.To]) { ok[e.To] = true; st.Push(e.To); }
        var sb = new System.Text.StringBuilder(); int n = 0, y = 0; foreach (var gr in MapData.Points.Where(p => p.Takeable || p.Npc).GroupBy(p => p.Area).OrderByDescending(g => g.Count()))
        {
            int a = 0, b = 0, none = 0; var miss = new List<string>(); foreach (var p in gr) { if (Locate(p.X, p.Y, p.Z, 6, out _) < 0) { none++; continue; } a++; if (Locate(p.X, p.Y, p.Z, 6, out _, i => ok[i]) >= 0) b++; else if (miss.Count < 3) miss.Add($"{p.Cat}({p.X:0},{p.Y:0},{p.Z:0})"); }
            n += a; y += b; sb.AppendLine($"{gr.Key}: {b}/{a}，附近没有地面 {none} {string.Join(" ", miss)}");
        }
        // 走不到的大块地面，以及离它最近的、走得到的地面
        var id = new int[_poly.Length]; int c = 0; var rev = new List<int>[_poly.Length]; for (int i = 0; i < id.Length; i++) foreach (var e in _adj[i]) (rev[e.To] ??= new()).Add(i);
        double Sz(P3[] p) { double z = 0; for (int k = 0; k < p.Length; k++) { var u = p[k]; var v = p[(k + 1) % p.Length]; z += u.X * (double)v.Z - v.X * (double)u.Z; } return Math.Abs(z / 2); }
        var lst = new List<(double Size, string T)>(); for (int i = 0; i < id.Length; i++)
        {
            if (ok[i] || id[i] != 0) continue; id[i] = ++c; var m = new List<int> { i }; for (int k = 0; k < m.Count; k++) { foreach (var e in _adj[m[k]]) if (!ok[e.To] && id[e.To] == 0) { id[e.To] = c; m.Add(e.To); } if (rev[m[k]] != null) foreach (int x in rev[m[k]]) if (!ok[x] && id[x] == 0) { id[x] = c; m.Add(x); } }
            double z = m.Sum(k => Sz(_poly[k])); if (z < 60) continue; bool outOnly = m.Any(k => _adj[k].Any(e => ok[e.To])); var near = new List<(double D, string T)>(); foreach (int k in m) foreach (var v in _poly[k]) { int q = Locate(v.X, v.Y, v.Z, 5, out var at, j => ok[j]); if (q >= 0) near.Add((D3(v, at), $"{v.X:0.0},{v.Y:0.0},{v.Z:0.0}→{at.X:0.0},{at.Y:0.0},{at.Z:0.0}")); }
            lst.Add((z, $"{z:0} 平米 在 {_poly[i][0].X:0},{_poly[i][0].Y:0},{_poly[i][0].Z:0} {(outOnly ? "能出来进不去" : "")} {string.Join("  ", near.OrderBy(v => v.D).Take(4).Select(v => $"[{v.D:0.0}] {v.T}"))}"));
        }
        foreach (var (_, t) in lst.OrderByDescending(v => v.Size).Take(45)) sb.AppendLine(t);
        return $"能走到 {y}/{n}，地面 {ok.Count(v => v)}/{ok.Length}\n" + sb;
    }
    /// <summary>诊断用：某处所在的地面和它的全部连接。</summary>
    public string Around(P3 o) { int i = Locate(o.X, o.Y, o.Z, 3, out var at); if (i < 0) return "没有地面"; static string T(P3 p) => $"{p.X:0.0},{p.Y:0.0},{p.Z:0.0}"; return $"{i} {T(at)}\n{string.Join(" ", _poly[i].Select(T))}\n" + string.Join("\n", _adj[i].Select(e => $"{e.Kind} {e.To} {T(e.A)} {T(e.B)} {e.Cost}")); }
    public string GroundTest(Collision c)
    {
        int n = 0, miss = 0; var h = new SortedDictionary<int, int>(); for (int i = 0; i < _poly.Length; i += 23) { var p = _poly[i]; double x = p.Average(v => v.X), y = p.Average(v => v.Y), z = p.Average(v => v.Z), t = c.Ground(x, y, z, 1.2, 2); n++; if (double.IsNaN(t)) miss++; else { int k = (int)Math.Round((t - y) * 5); h[k] = h.GetValueOrDefault(k) + 1; } }
        return $"抽查地面 {n}，下面没有模型 {miss}；高度差（×0.2 米）：" + string.Join(" ", h.Select(k => $"{k.Key}:{k.Value}"));
    }
    public static string Build(string src, string col, string dst)
    {
        var log = new System.Text.StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew(); void Tick(string t) => File.AppendAllText(dst + ".time", $"{clock.Elapsed.TotalSeconds:0.0} {t}\n"); File.Delete(dst + ".time"); var poly = new List<P3[]>(); var area = new List<byte>(); var nb = new List<int[]>(); var links = new List<(int T, P3 A, P3 B)>();
        using (var r = new BinaryReader(File.OpenRead(src)))
        {
            for (int c = r.ReadInt32(); c > 0; c--)
            {
                float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle(); r.ReadSingle(); var v = new P3[r.ReadInt32()]; for (int i = 0; i < v.Length; i++) v[i] = new(x + r.ReadUInt16() / 64f, y + r.ReadUInt16() / 64f, z + r.ReadUInt16() / 64f);
                int off = poly.Count; for (int q = r.ReadInt32(); q > 0; q--) { area.Add(r.ReadByte()); int k = r.ReadByte(); var p = new P3[k]; for (int i = 0; i < k; i++) p[i] = v[r.ReadInt32()]; var m = new int[k]; for (int i = 0; i < k; i++) { int o = r.ReadInt32(); m[i] = o < 0 ? -1 : off + o; } poly.Add(p); nb.Add(m); }
            }
            for (int c = r.ReadInt32(); c > 0; c--) links.Add((r.ReadInt32(), new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle())));
        }
        var C = Collision.Load(col, Collision.Solid); log.AppendLine(C.Info); var gone = new HashSet<int>(); /* 已经换成小格子的导航地面 */ var rect = new List<(int, List<List<int>>)>(); var extraE = new List<(int, Edge)>(); var extraB = new List<(int, P3, P3)>(); int navCount = poly.Count; Patch();
        // 敌人用的导航网格没有覆盖玩家能去的全部地方（例如梯子顶上的平台）：从梯子两端和物品旁边出发，按碰撞模型补出能站的地面
        void Patch()
        {
            var nav = new PathGraph { _poly = poly.ToArray(), _area = area.ToArray() }; nav.Index(); const double S = .5; var cell = new Dictionary<(int, int, int), (int I, double Y)>(); int seeds = 0, off0 = poly.Count; var dirty = new bool[off0]; var spots = new List<(double X, double Y, double Z)>[off0];
            // 岩石、墙体内部的空腔也有导航地面，但人进不去
            bool Buried(double x, double y, double z) { Collision.Skip = true; bool r = C.Buried(x, y + 1, z); Collision.Skip = false; return r; }
            // 导航网格不考虑只挡玩家的墙和栏杆：逐块检查，有东西挡着的整块换成小格子重新核对
            System.Threading.Tasks.Parallel.For(0, off0, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
            {
                var p = poly[i]; if (p[0].X < -1000) return; double x0 = p.Min(v => v.X), x1 = p.Max(v => v.X), z0 = p.Min(v => v.Z), z1 = p.Max(v => v.Z); var h = new Dictionary<(int, int), double>(); var l = new List<(double, double, double)>();
                for (int x = (int)Math.Floor(x0 / S); x * S <= x1; x++) for (int z = (int)Math.Floor(z0 / S); z * S <= z1; z++) { double cx = (x + .5) * S, cz = (z + .5) * S; if (nav.Locate(cx, p[0].Y, cz, .01, out var at, k => k == i) != i) continue; double g = C.Ground(cx, at.Y, cz, .6, 1); if (double.IsNaN(g)) continue; h[(x, z)] = g; l.Add((cx, g, cz)); }
                bool Bad(P3 a, P3 b) { bool B(float t) => !C.Clear(new(a.X, a.Y + t, a.Z), new(b.X, b.Y + t, b.Z)); Collision.Skip = true; bool r = B(.75f) || B(1.25f); Collision.Skip = false; return r; }
                P3 At(int x, int z, double g) => new((float)((x + .5) * S), (float)g, (float)((z + .5) * S)); bool d = false; if (h.Count == 0) d = p.Length > 0 && Buried(p.Average(v => v.X), p.Average(v => v.Y), p.Average(v => v.Z)); foreach (var ((x, z), g) in h) if ((x + z) % 2 == 0 && Buried((x + .5) * S, g, (z + .5) * S)) { d = true; break; }
                if (!d) foreach (var ((x, z), g) in h) { if (h.TryGetValue((x + 1, z), out double g1) && Bad(At(x, z, g), At(x + 1, z, g1)) || h.TryGetValue((x, z + 1), out g1) && Bad(At(x, z, g), At(x, z + 1, g1))) { d = true; break; } }
                // 和相邻地面交界的地方
                for (int k = 0; !d && k < p.Length; k++) { if (nb[i][k] < 0) continue; var a = p[k]; var b = p[(k + 1) % p.Length]; double len = D2(a.X, a.Z, b.X, b.Z); int m = Math.Max(1, (int)(len / .4)); float ox = (float)(-(b.Z - a.Z) / Math.Max(len, .01) * .25), oz = (float)((b.X - a.X) / Math.Max(len, .01) * .25); for (int t = 0; t < m; t++) { var c = Mix(a, b, (t + .5) / m); double g = C.Ground(c.X, c.Y, c.Z, .6, 1); if (double.IsNaN(g)) continue; if (Bad(new(c.X - ox, (float)g, c.Z - oz), new(c.X + ox, (float)g, c.Z + oz))) { d = true; break; } } }
                // 从每条通道走到另一条通道的直线，路线会这样穿过这块地面
                var door = new List<P3>(); for (int k = 0; !d && k < p.Length; k++) if (nb[i][k] >= 0) { var a = p[k]; var b = p[(k + 1) % p.Length]; double len = D3(a, b); foreach (double t in len > 2 ? new[] { .15, .5, .85 } : new[] { .5 }) door.Add(Mix(a, b, t)); }
                for (int u = 0; !d && u < door.Count; u++) for (int v = u + 1; !d && v < door.Count; v++)
                    {
                        double len = D2(door[u].X, door[u].Z, door[v].X, door[v].Z); int m = Math.Max(1, (int)Math.Ceiling(len / .7)); P3 q = default; bool has = false; for (int t = 0; t <= m; t++) { var c = Mix(door[u], door[v], (double)t / m); double g = C.Ground(c.X, c.Y, c.Z, .7, 1); if (double.IsNaN(g)) { has = false; continue; } var w = new P3(c.X, (float)g, c.Z); if (has && Bad(q, w)) { d = true; break; } q = w; has = true; }
                    }
                if (d) { dirty[i] = true; spots[i] = l; }
            });
            var fine = new Dictionary<(int, int), List<int>>(); for (int i = 0; i < off0; i++) if (!dirty[i]) { var p = poly[i]; for (int x = (int)Math.Floor((p.Min(v => v.X) - .2) / 2); x * 2 <= p.Max(v => v.X) + .2; x++) for (int z = (int)Math.Floor((p.Min(v => v.Z) - .2) / 2); z * 2 <= p.Max(v => v.Z) + .2; z++) { if (!fine.TryGetValue((x, z), out var l)) fine[(x, z)] = l = new(); l.Add(i); } }
            // 该位置是否在没有问题的导航地面上（含边缘 0.2 米）
            bool OnNav(double x, double y, double z)
            {
                if (!fine.TryGetValue(((int)Math.Floor(x / 2), (int)Math.Floor(z / 2)), out var l)) return false;
                foreach (int i in l)
                {
                    var p = poly[i]; int s = 0; bool inside = true; double hd = 9, hy = 0, wy = 0, ws = 0; for (int k = 0; k < p.Length; k++) { var a = p[k]; var b = p[k + 1 == p.Length ? 0 : k + 1]; double c = (b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X); if (Math.Abs(c) > 1e-7) { int q = Math.Sign(c); if (s == 0) s = q; else if (s != q) inside = false; } var m = Mix(a, b, Along(a, b, x, z)); double d = D2(x, z, m.X, m.Z); if (d < hd) { hd = d; hy = m.Y; } double w = 1 / (D2(x, z, a.X, a.Z) + .05); wy += a.Y * w; ws += w; }
                    if ((inside || hd <= .2) && Math.Abs((inside ? wy / ws : hy) - y) < .8) return true;
                }
                return false;
            }
            (int, int, int) K(int x, int z, double y) => (x, z, (int)Math.Floor(y / .6)); (int I, double Y)? At(int x, int z, double y) { for (int d = -1; d <= 1; d++) if (cell.TryGetValue(K(x, z, y + d * .6), out var c) && Math.Abs(c.Y - y) < .6) return c; return null; }
            bool Free(double x, double y, double z) { P3 P(double a, double b, double c) => new((float)(x + a), (float)(y + b), (float)(z + c)); return Pass(P(0, .4, 0), P(0, 1.7, 0)) && Pass(P(-.25, .9, 0), P(.25, .9, 0)) && Pass(P(0, .9, -.25), P(0, .9, .25)) && !Buried(x, y, z); }
            bool Pass(P3 a, P3 b) { Collision.Skip = true; bool ok = C.Clear(a, b); Collision.Skip = false; return ok; }
            int made0 = 2500; HashSet<(int, int)>? inside = null; var cs = new List<(int X, int Z, double Y)>(); var cn = new List<int[]>();
            void Flood(double x, double y, double z)
            {
                int gx = (int)Math.Floor(x / S), gz = (int)Math.Floor(z / S); var q = new Queue<(int X, int Z, double Y)>(); int made = 0;
                bool Add(int cx, int cz, double cy) { if (At(cx, cz, cy) != null || !Free((cx + .5) * S, cy, (cz + .5) * S)) return false; cell[K(cx, cz, cy)] = (cs.Count, cy); cs.Add((cx, cz, cy)); cn.Add(new[] { -1, -1, -1, -1 }); made++; q.Enqueue((cx, cz, cy)); return true; }
                if (OnNav(x, y, z)) return; double g0 = C.Ground((gx + .5) * S, y, (gz + .5) * S, .8, 1.5); if (double.IsNaN(g0) || OnNav((gx + .5) * S, g0, (gz + .5) * S) || !Add(gx, gz, g0)) return; seeds++;
                while (q.TryDequeue(out var c) && made < made0)
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = c.X + (d == 1 ? 1 : d == 3 ? -1 : 0), nz = c.Z + (d == 0 ? -1 : d == 2 ? 1 : 0); if (inside != null && !inside.Contains((nx, nz))) continue; double ux = (nx + .5) * S, uz = (nz + .5) * S, vx = (c.X + .5) * S, vz = (c.Z + .5) * S, y1 = C.Ground((ux + vx) / 2, c.Y, (uz + vz) / 2, .5, .5); if (double.IsNaN(y1)) continue; double g = C.Ground(ux, y1, uz, .5, .5); if (double.IsNaN(g)) continue;
                        if (!Pass(new((float)vx, (float)c.Y + .6f, (float)vz), new((float)ux, (float)g + .6f, (float)uz)) || !Pass(new((float)vx, (float)c.Y + 1.3f, (float)vz), new((float)ux, (float)g + 1.3f, (float)uz)) || OnNav(ux, g, uz)) continue;
                        if (At(nx, nz, g) == null && !Add(nx, nz, g)) continue; var o = At(nx, nz, g); var me = At(c.X, c.Z, c.Y); if (o == null || me == null) continue; cn[me.Value.I][d] = o.Value.I; cn[o.Value.I][(d + 2) % 4] = me.Value.I;
                    }
            }
            Tick($"逐块检查，被挡 {dirty.Count(v => v)}"); for (int i = 0; i < off0; i++) if (dirty[i]) { for (int k = 0; k < nb[i].Length; k++) { int o = nb[i][k]; if (o < 0) continue; for (int m = 0; m < nb[o].Length; m++) if (nb[o][m] == i) nb[o][m] = -1; nb[i][k] = -1; } }
            made0 = int.MaxValue; inside = new(); for (int i = 0; i < off0; i++) if (dirty[i]) foreach (var (x, _, z) in spots[i]) for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++) inside.Add(((int)Math.Floor(x / S) + dx, (int)Math.Floor(z / S) + dz)); for (int i = 0; i < off0; i++) if (dirty[i]) foreach (var (x, y, z) in spots[i]) Flood(x, y, z); made0 = 2500; Tick($"换成小格子 {cs.Count} 格，允许 {inside.Count}"); inside = null; int fix = cs.Count; log.AppendLine($"被挡住的导航地面 {dirty.Count(v => v)}/{off0}，换成小格子 {fix}");
            foreach (var (T, a, b) in links) if (T is 0 or 2) foreach (var p in new[] { a, b }) for (int k = 0; k < 16; k++) { double t = k % 8 * Math.PI / 4, d = k < 8 ? .7 : 1.3; Flood(p.X + Math.Cos(t) * d, p.Y, p.Z + Math.Sin(t) * d); }
            for (int i = 0; i < off0; i++) if (dirty[i]) { gone.Add(i); }
            foreach (var p in MapData.Points) if (p.Takeable) Flood(p.X, p.Y, p.Z); foreach (var p in MapData.Loot.Values) Flood(p.X, p.Y, p.Z);
            Tick("补地面"); int[] own = Enumerable.Repeat(-1, cs.Count).ToArray(), px = new int[cs.Count], pz = new int[cs.Count];
            for (int i = 0; i < cs.Count; i++)
            {   // 从一格开始向两个方向扩成长方形：每一格都要互相走得通，而且基本在一个平面上
                if (own[i] >= 0) continue; int W = 1, H = 1; var rows = new List<List<int>> { new() { i } }; double gx = 0, gz = 0; bool Fit(int k, int x, int z) => Math.Abs(cs[k].Y - (cs[i].Y + gx * x + gz * z)) < .8;
                if (cn[i][1] is >= 0 and var r1) gx = cs[r1].Y - cs[i].Y; if (cn[i][2] is >= 0 and var d1) gz = cs[d1].Y - cs[i].Y; bool cx = true, cz = true;
                while ((cx || cz) && W < 16 && H < 16)
                {
                    if (cx) { var add = new List<int>(); for (int z = 0; z < H; z++) { int k = cn[rows[z][W - 1]][1]; if (k < 0 || own[k] >= 0 || !Fit(k, W, z) || z > 0 && cn[add[z - 1]][2] != k) break; add.Add(k); } if (add.Count == H) { for (int z = 0; z < H; z++) rows[z].Add(add[z]); W++; } else cx = false; }
                    if (cz) { var add = new List<int>(); for (int x = 0; x < W; x++) { int k = cn[rows[H - 1][x]][2]; if (k < 0 || own[k] >= 0 || !Fit(k, x, H) || x > 0 && cn[add[x - 1]][1] != k) break; add.Add(k); } if (add.Count == W) { rows.Add(add); H++; } else cz = false; }
                }
                int id = poly.Count; for (int z = 0; z < H; z++) for (int x = 0; x < W; x++) { int k = rows[z][x]; own[k] = id; } P3 V(int x, int z) => new((float)((cs[i].X + x) * S), (float)(cs[rows[z == 0 ? 0 : H - 1][x == 0 ? 0 : W - 1]].Y + .15), (float)((cs[i].Z + z) * S)); poly.Add(new[] { V(0, 0), V(W, 0), V(W, H), V(0, H) }); area.Add(0); nb.Add(new[] { -1, -1, -1, -1 });
                rect.Add((id, rows));
            }
            foreach (var (id, rows) in rect)
            {   // 四条边：相邻格子走得通的地方是通道，其余是边界；连续的并成一段
                int W = rows[0].Count, H = rows.Count; var p = poly[id]; for (int d = 0; d < 4; d++)
                {
                    int m = d % 2 == 0 ? W : H; int C1(int t) => d == 0 ? rows[0][t] : d == 2 ? rows[H - 1][t] : d == 1 ? rows[t][W - 1] : rows[t][0]; int To(int t) { int k = cn[C1(t)][d]; return k < 0 ? -1 : own[k]; } P3 a = d switch { 0 => p[0], 1 => p[1], 2 => p[3], _ => p[0] }, b = d switch { 0 => p[1], 1 => p[2], 2 => p[2], _ => p[3] };
                    for (int t = 0; t < m;) { int o = To(t), u = t + 1; while (u < m && To(u) == o) u++; var x = Mix(a, b, (double)t / m); var y = Mix(a, b, (double)u / m); if (d >= 2) (x, y) = (y, x); if (o >= 0) extraE.Add((id, new(o, Kind.Walk, x, y, 0))); else extraB.Add((id, x, y)); t = u; }
                }
            }
            log.AppendLine($"补出的地面 {cs.Count} 格，合并成 {poly.Count - off0} 块，起点 {seeds}"); Tick("合并");
        }
        int n = poly.Count; var par = Enumerable.Range(0, n).ToArray(); int Fd(int x) { while (par[x] != x) x = par[x] = par[par[x]]; return x; }
        log.AppendLine($"可走地面 {poly.Count - gone.Count}"); double Area(P3[] p) { double s = 0; for (int k = 0; k < p.Length; k++) { var a = p[k]; var b = p[(k + 1) % p.Length]; s += a.X * (double)b.Z - b.X * (double)a.Z; } return s / 2; }
        var E = new List<(int A, Edge E)>(); var be = new List<(int P, P3 A, P3 B)>();
        E.AddRange(extraE); be.AddRange(extraB); foreach (var (a, e) in extraE) par[Fd(a)] = Fd(e.To);
        for (int i = 0; i < navCount; i++) for (int k = 0; k < nb[i].Length; k++) { var a = poly[i][k]; var b = poly[i][(k + 1) % poly[i].Length]; if (nb[i][k] >= 0) { E.Add((i, new(nb[i][k], Kind.Walk, a, b, 0))); par[Fd(i)] = Fd(nb[i][k]); } else if (!gone.Contains(i) && D2(a.X, a.Z, b.X, b.Z) > .05) be.Add((i, a, b)); }
        var size = new double[n]; void Size() { Array.Clear(size); for (int i = 0; i < n; i++) size[Fd(i)] += Math.Abs(Area(poly[i])); } void Log(string t) { Size(); log.AppendLine($"{t}: 连接 {E.Count}，大块（>200 平米）{size.Count(s => s > 200)}，最大 {string.Join(" ", size.OrderByDescending(s => s).Take(8).Select(s => s.ToString("0")))}"); }
        Log("网内"); var H = new Dictionary<long, List<int>>(); for (int j = 0; j < be.Count; j++) { var (_, a, b) = be[j]; int m = Math.Max(1, (int)(D2(a.X, a.Z, b.X, b.Z) * 2)); long last = long.MinValue; for (int t = 0; t <= m; t++) { var p = Mix(a, b, (double)t / m); long key = Key((int)Math.Floor(p.X), (int)Math.Floor(p.Z)); if (key != last) { if (!H.TryGetValue(key, out var l)) H[key] = l = new(); if (l.Count == 0 || l[^1] != j) l.Add(j); last = key; } } }
        void Join(double tol, double dy, Kind kind, Func<double, double, float> cost, double keep, bool sameOk)
        {
            var best = new Dictionary<(int, int, int, int), (double D, int A, int B, P3 P, P3 Q, P3 U, P3 V)>(); int R = (int)Math.Ceiling(tol); var root = Enumerable.Range(0, n).Select(Fd).ToArray(); Size(); var sz = (double[])size.Clone();
            for (int j = 0; j < be.Count; j++)
            {
                var (ia, a, b) = be[j]; if (sz[root[ia]] < 1.5) continue; double len = D2(a.X, a.Z, b.X, b.Z); int m = Math.Max(1, (int)(len / .7));
                for (int t = 0; t < m; t++)
                {
                    var p = Mix(a, b, (t + .5) / m); int cx = (int)Math.Floor(p.X), cz = (int)Math.Floor(p.Z);
                    for (int gx = cx - R; gx <= cx + R; gx++) for (int gz = cz - R; gz <= cz + R; gz++) if (H.TryGetValue(Key(gx, gz), out var l)) foreach (int h in l)
                                {
                                    var (ib, u, v) = be[h]; if (ib == ia || sz[root[ib]] < 1.5 || !sameOk && root[ia] == root[ib] || sameOk && (nb[ia].Contains(ib) || ia >= navCount || ib >= navCount)) continue; /* 小格子之间已经逐格核对过 */ var q = Mix(u, v, Along(u, v, p.X, p.Z)); double d = D2(p.X, p.Z, q.X, q.Z), vy = Math.Abs(p.Y - q.Y); if (d > tol || vy > dy) continue;
                                    var k = sameOk ? (Math.Min(ia, ib), Math.Max(ia, ib), 0, 0) : (Math.Min(root[ia], root[ib]), Math.Max(root[ia], root[ib]), (int)Math.Floor(p.X / keep), (int)Math.Floor(p.Z / keep)); double sc = d + vy * .5; if (best.TryGetValue(k, out var o) && o.D <= sc) continue; best[k] = (sc, ia, ib, p, q, a, b);
                                }
                }
            }
            foreach (var (_, A, B, p, q, a, b) in best.Values)
            {
                float c = cost(D2(p.X, p.Z, q.X, q.Z), Math.Abs(p.Y - q.Y));
                if (kind <= Kind.Step) { double w = Math.Min(.35, D2(a.X, a.Z, b.X, b.Z) / 2), len = Math.Max(1e-6, D2(a.X, a.Z, b.X, b.Z)), t0 = Along(a, b, p.X, p.Z); var s0 = Mix(a, b, Math.Max(0, t0 - w / len)); var s1 = Mix(a, b, Math.Min(1, t0 + w / len)); E.Add((A, new(B, kind, s0, s1, c))); E.Add((B, new(A, kind, s1, s0, c))); }
                else { E.Add((A, new(B, kind, p, q, c))); E.Add((B, new(A, kind, q, p, c))); }
                par[Fd(A)] = Fd(B);
            }
        }
        var tmp = new PathGraph { _poly = poly.Select((p, i) => gone.Contains(i) ? Array.Empty<P3>() : p).ToArray(), _area = area.ToArray() }; tmp.Index();
        void Verify(Collision C)
        {
            P3 Up(P3 p, double y) => new(p.X, (float)y, p.Z); bool Has(P3 p) => !double.IsNaN(C.Ground(p.X, p.Y, p.Z, .5, 1.2));
            // 两条平行线都不碰到东西才算过得去，避免从栏杆缝里钻过去
            bool Open(P3 a, P3 b) { double dx = b.X - a.X, dz = b.Z - a.Z, l = Math.Sqrt(dx * dx + dz * dz); if (l < .05) return C.Clear(a, b); float ox = (float)(-dz / l * .22), oz = (float)(dx / l * .22); return C.Clear(new(a.X + ox, a.Y, a.Z + oz), new(b.X + ox, b.Y, b.Z + oz)) && C.Clear(new(a.X - ox, a.Y, a.Z - oz), new(b.X - ox, b.Y, b.Z - oz)); }
            bool Walk(P3 a, P3 b)
            {
                double d = D2(a.X, a.Z, b.X, b.Z); int m = Math.Max(1, (int)Math.Ceiling(d / .25)); double y = C.Ground(a.X, a.Y, a.Z, .5, 1.2); if (double.IsNaN(y)) return false; var q = Up(a, y);
                for (int i = 1; i <= m; i++) { var t = Mix(a, b, (double)i / m); double g = C.Ground(t.X, y, t.Z, .55, .55); if (double.IsNaN(g)) return false; var n = Up(t, g); if (!C.Clear(Up(q, q.Y + .6), Up(n, g + .6)) || !C.Clear(Up(q, q.Y + 1.3), Up(n, g + 1.3))) return false; q = n; y = g; }
                return Math.Abs(y - b.Y) < .7 && Open(Up(a, a.Y + .8), Up(b, b.Y + .8));
            }
            bool Over(P3 low, P3 up) => new[] { .45, .8, 1.1, 1.5 }.All(h => Open(Up(low, up.Y + h), Up(up, up.Y + h)) && C.Clear(Up(low, up.Y + h), Up(up, up.Y + h))) && C.Clear(Up(low, low.Y + .4), Up(low, up.Y + 1.1));
            // 连接点在地面边缘，要先能从这块地面里面走到边缘
            bool In(int i, P3 p) { var c = Mix(p, Mid(poly[i]), Math.Min(1, .35 / (D3(p, Mid(poly[i])) + .01))); double g = C.Ground(p.X, p.Y, p.Z, .5, 1.2), h = C.Ground(c.X, c.Y, c.Z, .6, 1.2); if (double.IsNaN(g) || double.IsNaN(h)) return true; Collision.Skip = true; bool ok = C.Clear(Up(c, h + .7), Up(p, g + .7)) && C.Clear(Up(c, h + 1.25), Up(p, g + 1.25)); Collision.Skip = false; return ok; }
            // 剧情障碍、建设项目出现前后各核对一次：任何一种情况能过就保留，只在一种情况下能过的加很高的代价
            static (bool Any, bool Sure) Both(Func<bool> f) { bool a = f(); Collision.Skip = true; bool b = f(); Collision.Skip = false; _open = b; return (a || b, a && b); }
            // 只差一点就相连的地面：有碰撞模型时必须真的走得过去
            int cut = 0; E.RemoveAll(e => { if (e.E.Kind != Kind.Step) return false; var m = Mix(e.E.A, e.E.B, .5); var p = Mix(m, Mid(poly[e.A]), Math.Min(1, .5 / (D3(m, Mid(poly[e.A])) + .01))); var q = Mix(m, Mid(poly[e.E.To]), Math.Min(1, .5 / (D3(m, Mid(poly[e.E.To])) + .01))); if (!Has(p) || !Has(q)) return false; var (yes, _) = Both(() => C.Clear(Up(p, p.Y + .9), Up(q, q.Y + .9)) || Walk(p, q)); if (!yes) cut++; return !yes; });
            static P3 Mid(P3[] p) => new(p.Average(v => v.X), p.Average(v => v.Y), p.Average(v => v.Z));
            Size(); var sz = (double[])size.Clone(); var root = Enumerable.Range(0, n).Select(Fd).ToArray(); var found = new System.Collections.Concurrent.ConcurrentBag<(int A, int B, Kind K, P3 P, P3 Q, double C)>();
            System.Threading.Tasks.Parallel.For(0, be.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, j =>
            {
                var (ia, a, b) = be[j]; if (sz[root[ia]] < 1.5) return; int m = Math.Max(1, (int)(D2(a.X, a.Z, b.X, b.Z) / .7)); var got = new Dictionary<(int, int), int>();
                for (int t = 0; t < m; t++)
                {
                    var p = Mix(a, b, (t + .5) / m); int cx = (int)Math.Floor(p.X), cz = (int)Math.Floor(p.Z); bool? has = null; var near = new List<(double S, int I, P3 Q)>();
                    for (int gx = cx - 3; gx <= cx + 3; gx++) for (int gz = cz - 3; gz <= cz + 3; gz++) if (H.TryGetValue(Key(gx, gz), out var l)) foreach (int h in l)
                                {
                                    var (ib, u, v) = be[h]; if (ib == ia || sz[root[ib]] < 1.5) continue; var q = Mix(u, v, Along(u, v, p.X, p.Z)); double d = D2(p.X, p.Z, q.X, q.Z), dy = q.Y - p.Y; if (d > 3.3 || dy > 2.7 && dy > d || dy < -7) continue; if (root[ia] == root[ib] && Math.Abs(dy) < .5 && d < 1) continue; near.Add((d + Math.Abs(dy) * .3, ib, q));
                                }
                    near.Sort((x, y) => x.S.CompareTo(y.S)); int tried = 0, same = 0; var seen = new HashSet<int>(); // 优先核对还没连通的地面
                    foreach (var (_, ib, q) in near)
                    {
                        if (!seen.Add(ib)) continue; if (root[ia] == root[ib] ? ++same > 4 : ++tried > 16) continue; if (!(has ??= Has(p) && In(ia, p))) break; double d = D2(p.X, p.Z, q.X, q.Z), dy = q.Y - p.Y; if (!Has(q) || !In(ib, q)) continue;
                        void Put(Kind k, double c, bool sure) => found.Add((ia, ib, k, p, q, sure ? c : c + (_open ? Sometimes : Maybe))); (bool Any, bool Sure) t1;
                        if (Math.Abs(dy) <= Math.Max(.6, d * 1.2)) { t1 = Both(() => Walk(p, q)); if (t1.Any) Put(Kind.Pass, .2 + d, t1.Sure); if (t1.Sure) continue; }
                        if (Math.Abs(dy) <= .5 && d > .8) { t1 = Both(() => Over(q, p) && Over(p, q)); if (t1.Any) Put(Kind.Drop, 4 + d, t1.Sure); if (t1.Sure) continue; } // 助跑跳过缺口
                        if (dy < -.5 && d <= (dy < -3 ? 2.2 : 3.3)) { t1 = Both(() => Over(q, p)); if (t1.Any) Put(Kind.Drop, 1.5 + d - dy * .5 + Math.Max(0, -dy - 3) * 2, t1.Sure); }
                        if (dy > .3 && dy <= 2.7 && d <= 1.7) { t1 = Both(() => C.Ledge(p, q, q.Y - .1) && Over(p, q)); if (t1.Any) Put(Kind.Climb, 3 + dy, t1.Sure); }
                    }
                }
            });
            Tick("找连接"); // 没有碰撞模型的地方：只接几乎贴在一起的小台阶
            int old = E.Count; Join(.8, .6, Kind.Step, (d, y) => (float)(1 + d * 2 + y), 3, false); int bare = 0; for (int i = E.Count - 1; i >= old; i--) { var m = E[i].E.A; if (Has(m)) E.RemoveAt(i); else bare++; }
            var best = new Dictionary<(int, int, Kind, int, int, int, int, int), (int A, int B, Kind K, P3 P, P3 Q, double C)>(); foreach (var f in found) { double cs = root[f.A] == root[f.B] ? 5 : 2; int C3(float v) => (int)Math.Floor(v / cs); var k = (root[f.A], root[f.B], f.C >= Maybe ? f.K + 100 : f.K, C3(f.P.X), C3(f.P.Z), C3(f.Q.X), C3(f.Q.Z), C3(f.P.Y)); if (!best.TryGetValue(k, out var o) || f.C < o.C) best[k] = f; }
            foreach (var f in best.Values) E.Add((f.A, new(f.B, f.K, f.P, f.Q, (float)f.C)));
            log.AppendLine($"拆掉走不通的拼接 {cut}；走过去 {best.Values.Count(f => f.K == Kind.Pass)}，跳下 {best.Values.Count(f => f.K == Kind.Drop)}，爬上 {best.Values.Count(f => f.K == Kind.Climb)}；没有模型的小台阶 {bare}；其中随剧情变化 {best.Values.Count(f => f.C >= Maybe)}");
            // 可以爬的墙面：把同一片墙上下能站的地方接起来
            var cell = new Dictionary<(int, int, int), int>(); var up = new List<int>(); int Ro(int x) { while (up[x] != x) x = up[x] = up[up[x]]; return x; }
            for (int i = 0; i < C.Flag.Length; i++) if ((C.Flag[i] & Collision.Climb) != 0) { var v = C.V; int o = i * 9; P3 a = new(v[o], v[o + 1], v[o + 2]), b = new(v[o + 3], v[o + 4], v[o + 5]), c = new(v[o + 6], v[o + 7], v[o + 8]); int s = 1 + (int)(Math.Max(D3(a, b), Math.Max(D3(b, c), D3(a, c))) * 2); for (int x = 0; x <= s; x++) for (int y = 0; x + y <= s; y++) { var p = new P3(a.X + (b.X - a.X) * x / s + (c.X - a.X) * y / s, a.Y + (b.Y - a.Y) * x / s + (c.Y - a.Y) * y / s, a.Z + (b.Z - a.Z) * x / s + (c.Z - a.Z) * y / s); var k = ((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z)); if (!cell.ContainsKey(k)) { cell[k] = up.Count; up.Add(up.Count); } } }
            foreach (var ((x, y, z), i) in cell) for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) if (cell.TryGetValue((x + dx, y + dy, z + dz), out int k)) up[Ro(i)] = Ro(k);
            int walls = 0, wl = 0; foreach (var gr in cell.GroupBy(k => Ro(k.Value))) { walls++; var st = new Dictionary<(int, int, int), (int I, P3 P)>(); foreach (var ((x, y, z), _) in gr) { int i = tmp.Locate(x + .5, y + .5, z + .5, 1.6, out var p, q => sz[root[q]] >= 3); if (i >= 0 && Math.Abs(p.Y - y - .5) < 1.8) st.TryAdd(((int)Math.Floor(p.X / 3), (int)Math.Floor(p.Y / 2), (int)Math.Floor(p.Z / 3)), (i, p)); } var l = st.Values.OrderBy(v => v.P.Y).ToList(); for (int x = 0; x < l.Count; x++) for (int y = x + 1; y < l.Count; y++) if (l[x].I != l[y].I && l[y].P.Y - l[x].P.Y > 1 && l.Count <= 40) { wl++; float c = (float)(3 + D3(l[x].P, l[y].P) * 1.5); E.Add((l[x].I, new(l[y].I, Kind.Climb, l[x].P, l[y].P, c))); E.Add((l[y].I, new(l[x].I, Kind.Climb, l[y].P, l[x].P, c))); } }
            log.AppendLine($"可爬墙面 {walls} 片，连接 {wl}"); for (int i = 0; i < n; i++) par[i] = i; foreach (var (a, e) in E) par[Fd(a)] = Fd(e.To);
        }
        Join(.3, .8, Kind.Step, (d, y) => .01f, 1, true); Log("拼接网格"); Tick("拼接"); Verify(C); Tick("核对"); Log("按碰撞模型核对后");
        // 去掉没有用的捷径：不走它、只走相连的地面也差不多远
        void Thin()
        {
            var at = new List<Edge>[n]; for (int i = 0; i < n; i++) at[i] = new(); foreach (var (a, e) in E) if (e.Kind <= Kind.Step) at[a].Add(e); var drop = new bool[E.Count];
            System.Threading.Tasks.Parallel.For(0, E.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
            {
                var (a, e) = E[i]; if (e.Kind is not (Kind.Pass or Kind.Drop or Kind.Climb)) return; double max = 1.25 * (D3(e.A, e.B) + (e.Cost >= Maybe ? e.Cost - Maybe : e.Cost)) + 2; var best = new Dictionary<int, double> { [a] = 0 }; var q = new PriorityQueue<(int I, P3 P), double>(); q.Enqueue((a, e.A), 0);
                while (q.TryDequeue(out var c, out double d)) { if (d > best[c.I]) continue; if (c.I == e.To) { if (d + D3(c.P, e.B) <= max) { drop[i] = true; return; } } if (best.Count > 400) return; foreach (var x in at[c.I]) { var p = Mix(x.A, x.B, Along(x.A, x.B, e.B.X, e.B.Z)); double t = d + D3(c.P, p); if (t > max || best.TryGetValue(x.To, out double o) && o <= t) continue; best[x.To] = t; q.Enqueue((x.To, p), t); } }
            });
            int had = E.Count, k = 0; var keep = new List<(int A, Edge E)>(); for (int i = 0; i < E.Count; i++) if (!drop[i]) keep.Add(E[i]); else k++; E.Clear(); E.AddRange(keep); log.AppendLine($"去掉多余的捷径 {k}，剩余连接 {E.Count}");
        }
        int miss = 0, used = 0; Size(); var big = (double[])size.Clone(); var rt0 = Enumerable.Range(0, n).Select(Fd).ToArray(); bool Big(int i) => big[rt0[i]] >= 3;
        foreach (var (T, a, b) in links)
        {
            if (T == 3)
            {   // 吊桥放下后的桥面
                int i = tmp.Locate(a.X, a.Y, a.Z, 2.5, out var p, Big), k = tmp.Locate(b.X, b.Y, b.Z, 2.5, out var q, x => Big(x) && x != i); if (i < 0 || k < 0) { miss++; log.AppendLine($"吊桥没接上 {a}"); continue; } used++;
                E.Add((i, new(k, Kind.Bridge, p, q, (float)D3(p, q)))); E.Add((k, new(i, Kind.Bridge, q, p, (float)D3(p, q)))); par[Fd(i)] = Fd(k);
            }
            else if (T == 1) continue; // 这些点只给敌人用，玩家不能跳
            else
            {
                List<(int I, P3 P)> Near(P3 o, int not)
                {
                    var l = new List<(int I, P3 P)>(); var used2 = new HashSet<int>(); (int I, P3 P)? first = null;
                    for (int t = 0; t < 8 && l.Count < 3; t++) { int x = tmp.Locate(o.X, o.Y, o.Z, 4, out var p, q => q != not && Big(q) && !used2.Contains(rt0[q])); if (x < 0) break; used2.Add(rt0[x]); if (Math.Abs(p.Y - o.Y) < 6) first ??= (x, p); if (Math.Abs(p.Y - o.Y) > 2.5) continue; P3 u = new(o.X, o.Y + 1, o.Z), v = new(p.X, p.Y + 1, p.Z); bool ok = C.Clear(u, v); if (!ok) { Collision.Skip = true; ok = C.Clear(u, v); Collision.Skip = false; } if (ok) l.Add((x, p)); }
                    if (first is { } f && !l.Contains(f)) l.Add(f); return l;
                }
                var from = Near(a, -1); var to = Near(b, from.Count > 0 && T == 0 ? from[0].I : -1); if (from.Count == 0 || to.Count == 0) { miss++; log.AppendLine($"没接上 {(T == 0 ? "梯子" : "传送")} {a} → {b} {(from.Count == 0 ? "起点" : "")}{(to.Count == 0 ? "终点" : "")}"); continue; } used++; var kd = T == 0 ? Kind.Ladder : Kind.Teleport;
                foreach (var (i, p) in from) foreach (var (k, q) in to) { if (i == k) continue; float c = T == 0 ? (float)(3 + D3(p, q)) : 12; E.Add((i, new(k, kd, p, q, c))); if (T == 0) E.Add((k, new(i, kd, q, p, c))); par[Fd(i)] = Fd(k); }
            }
        }
        Log($"梯子、吊桥和传送（接上 {used}，没接上 {miss}）");
        Tick("接梯子"); Thin(); Tick("去掉多余连接"); var hit = new bool[n]; { var at = new List<int>[n]; foreach (var (a, e) in E) (at[a] ??= new()).Add(e.To); var st = new Stack<int>(); for (int i = 0; i < navCount; i++) if (!gone.Contains(i)) { hit[i] = true; st.Push(i); } while (st.TryPop(out int i)) if (at[i] != null) foreach (int k in at[i]) if (!hit[k]) { hit[k] = true; st.Push(k); } log.AppendLine($"上不去的小格子 {n - gone.Count - hit.Count(v => v)}"); }
        Size(); var keepIdx = new int[n]; int kn = 0; for (int i = 0; i < n; i++) keepIdx[i] = size[Fd(i)] >= 20 && hit[i] && !gone.Contains(i) ? kn++ : -1; E = E.Where(e => keepIdx[e.A] >= 0 && keepIdx[e.E.To] >= 0).ToList();
        // 按位置排序，相邻的地面编号也接近，文件更小
        var ord = Enumerable.Range(0, n).Where(i => keepIdx[i] >= 0).OrderBy(i => (Math.Floor(poly[i][0].X / 8), Math.Floor(poly[i][0].Z / 8))).ThenBy(i => poly[i][0].Y).ToArray(); for (int i = 0; i < ord.Length; i++) keepIdx[ord[i]] = i;
        var cols = Enumerable.Range(0, 9).Select(_ => new MemoryStream()).ToArray(); void U(int c, int v) { uint u = (uint)v; while (u > 127) { cols[c].WriteByte((byte)(u | 128)); u >>= 7; } cols[c].WriteByte((byte)u); } void D(int c, int v) => U(c, v << 1 ^ v >> 31); static int Q(float v) => (int)Math.Round(v * 32);
        U(0, kn); int px = 0, py = 0, pz = 0; foreach (int i in ord) { U(0, area[i]); U(0, poly[i].Length); int x = px, y = py, z = pz; for (int k = 0; k < poly[i].Length; k++) { var p = poly[i][k]; D(1, Q(p.X) - x); D(2, Q(p.Y) - y); D(3, Q(p.Z) - z); (x, y, z) = (Q(p.X), Q(p.Y), Q(p.Z)); if (k == 0) (px, py, pz) = (x, y, z); } }
        // 统一公共边方向：从来的一侧看，A 在左、B 在右；两个方向相同的步行连接只写一次
        var outE = new List<(int To, Kind K, P3 A, P3 B, float C)>[kn]; for (int i = 0; i < kn; i++) outE[i] = new(); foreach (var (a, e) in E) { bool flip = e.Kind <= Kind.Step && Area(poly[a]) > 0; outE[keepIdx[a]].Add((keepIdx[e.To], e.Kind, flip ? e.B : e.A, flip ? e.A : e.B, e.Cost)); }
        (int, int, int) Tq(P3 p) => (Q(p.X), Q(p.Y), Q(p.Z)); var skip = new HashSet<(int, int, (int, int, int), (int, int, int))>(); for (int i = 0; i < kn; i++)
        {
            var o = poly[ord[i]][0]; var l = new List<((int To, Kind K, P3 A, P3 B, float C) E, bool Two)>(); foreach (var e in outE[i].OrderBy(e => e.To)) { if (e.K == Kind.Walk && skip.Contains((i, e.To, Tq(e.A), Tq(e.B)))) continue; bool two = e.K == Kind.Walk && e.To > i && outE[e.To].Any(f => f.To == i && f.K == Kind.Walk && Tq(f.A) == Tq(e.B) && Tq(f.B) == Tq(e.A)); if (two) skip.Add((e.To, i, Tq(e.B), Tq(e.A))); l.Add((e, two)); }
            U(4, l.Count); foreach (var (e, two) in l) { D(5, e.To - i); U(4, (int)e.K | (two ? 16 : 0)); if (e.K != Kind.Walk) U(8, (int)Math.Round(e.C * 16)); D(6, Q(e.A.X) - Q(o.X)); D(7, Q(e.A.Y) - Q(o.Y)); D(6, Q(e.A.Z) - Q(o.Z)); D(6, Q(e.B.X) - Q(e.A.X)); D(7, Q(e.B.Y) - Q(e.A.Y)); D(6, Q(e.B.Z) - Q(e.A.Z)); }
        }
        var raw = new MemoryStream(); foreach (var c in cols) raw.Write(BitConverter.GetBytes((int)c.Length)); foreach (var c in cols) c.WriteTo(raw); var pack = new byte[BrotliEncoder.GetMaxCompressedLength((int)raw.Length)]; if (!BrotliEncoder.TryCompress(raw.GetBuffer().AsSpan(0, (int)raw.Length), pack, out int len, 9, 24)) throw new InvalidOperationException("压缩失败"); File.WriteAllBytes(dst, pack[..len]);
        log.AppendLine("各列 KB " + string.Join(" ", cols.Select(c => c.Length / 1024)));
        log.AppendLine($"保留多边形 {kn}/{n}，文件 {new FileInfo(dst).Length / 1024} KB"); return log.ToString();
    }
}
