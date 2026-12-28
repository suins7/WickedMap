using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text.Json; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging;
namespace WickedMap;

public sealed class Pt
{
    public string Id = "", Cat = "", Kind = "", Raw = "", Area = "", Shop = ""; public double X, Y, Z; public int Guid, Variant, Tier; public bool Once;
    /// <summary>会被采集或拿走的点（其余是设施、NPC 等）。</summary>
    public bool Takeable; /* 商人和发布悬赏的 NPC：会走动、换位置，要用实时坐标 */ public bool Npc => Cat is "商人" or "悬赏";
    /// <summary>重叠或互斥的点合并后，只画代表点；代表点的 Members 含自己。</summary>
    public Pt? Rep; public List<Pt> Members = new();
    /// <summary>游戏确认的实时情况：Here 为确实在场（商人会带实时坐标），Absent 为当前没有出现。</summary>
    public bool Here, Absent, Opened, Random; public double LX, LY, LZ;
}
public sealed record Style(string Glyph, Color Color, string Group);

public sealed class Region
{
    public string File { get; set; } = ""; public string Name { get; set; } = ""; public double X0 { get; set; } public double Z0 { get; set; } public double X1 { get; set; } public double Z1 { get; set; } public double Y0 { get; set; } public double Y1 { get; set; } public double Scale { get; set; }
    BitmapImage? _img;
    [System.Text.Json.Serialization.JsonIgnore] public BitmapImage Image { get { if (_img == null) { _img = new BitmapImage(); _img.BeginInit(); _img.CacheOption = BitmapCacheOption.OnLoad; using var st = MapData.Open("maps/" + File); _img.StreamSource = st; _img.EndInit(); _img.Freeze(); } return _img; } }
    public void Unload() => _img = null;
    public bool Contains(double x, double z) => x >= X0 && x <= X1 && z >= Z0 && z <= Z1;
}

public static class MapData
{
    public static Stream Open(string name) => typeof(MapData).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
    static Color C(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    public static readonly Dictionary<string, Style> Styles = new()
    {
        ["钥匙"] = new("钥", C(0xFF4FA3), "重要"), ["关键道具"] = new("要", C(0xFF9ACB), "重要"), ["宝箱"] = new("箱", C(0xFFB020), "重要"), ["发光物品"] = new("光", C(0xFFE36E), "重要"), ["上锁的门"] = new("锁", C(0xE07050), "重要"), ["Boss门"] = new("王", C(0xF04040), "重要"),
        ["木材"] = new("木", C(0x9CCB6B), "资源"), ["铜矿"] = new("铜", C(0xE08A4F), "资源"), ["铁矿"] = new("铁", C(0xA9B4C2), "资源"), ["银矿"] = new("银", C(0xE4ECF5), "资源"), ["挖掘点"] = new("挖", C(0xC79A63), "资源"), ["钓鱼点"] = new("鱼", C(0x58B7F0), "资源"),
        ["草药"] = new("草", C(0x57D68D), "采集"), ["蘑菇"] = new("菇", C(0xF2994A), "采集"), ["蔬果"] = new("果", C(0xEB6A6A), "采集"), ["螃蟹"] = new("蟹", C(0xD98CE0), "采集"),
        ["低语点"] = new("语", C(0x7FE3E0), "设施"), ["商人"] = new("商", C(0xC5A3FF), "设施"), ["悬赏"] = new("赏", C(0xFF8A7A), "设施"), ["篝火"] = new("火", C(0xFF8855), "设施"), ["出入口"] = new("入", C(0x9FB8FF), "设施"), ["梯子"] = new("梯", C(0xB8A890), "设施"), ["床"] = new("床", C(0xB0C4DE), "设施"), ["加工台"] = new("工", C(0xC0C0A0), "设施"), ["公共箱"] = new("公", C(0xD0B080), "设施"), ["其他"] = new("其", C(0xBBBBBB), "设施"),
    };
    public static readonly HashSet<int> MerchantIds = new(), DoorIds = new(), BountyIds = new(); public static List<Pt> Points = new(); public static List<Region> Regions = new();
    /// <summary>随机战利品的全部候选位置（刷新点编号 → 点）。</summary>
    public static readonly Dictionary<int, Pt> Loot = new();
    /// <summary>本次运行中确认已经刷出来的随机宝箱和发光物品。</summary>
    public static readonly Dictionary<int, Pt> Spawned = new();
    public static IEnumerable<Pt> All => Points.Concat(Spawned.Values);

    public static void Load()
    {
        Gates.Load(); using var d = JsonDocument.Parse(Open("points.json"));
        foreach (var e in d.RootElement.EnumerateArray())
        {
            string S(string k) => e.TryGetProperty(k, out var v) ? v.GetString() ?? "" : ""; int I(string k) => e.TryGetProperty(k, out var v) ? (int)v.GetInt64() : 0;
            var p = new Pt { Cat = S("c"), Kind = S("t"), Raw = S("n"), Shop = S("k"), Area = S("a"), X = e.GetProperty("x").GetDouble(), Y = e.GetProperty("y").GetDouble(), Z = e.GetProperty("z").GetDouble(), Guid = I("g"), Variant = I("v"), Tier = I("tier"), Once = I("once") == 1 };
            if (p.Kind == "钥匙") { p.Cat = "钥匙"; if (Gates.KeyBoxes.TryGetValue(p.Guid, out var kb) && kb.Conds.Length > 0) p.Variant = 2; }
            p.Id = $"{p.Guid}@{p.X:0},{p.Z:0}"; p.Takeable = Styles.TryGetValue(p.Cat, out var s) && s.Group is "资源" or "采集" || p.Cat is "宝箱" or "发光物品" or "关键道具" or "钥匙" or "上锁的门"; Points.Add(p); if (p.Cat == "悬赏") BountyIds.Add(p.Guid); if (p.Npc) MerchantIds.Add(p.Guid); if (p.Cat == "上锁的门") { DoorIds.Add(p.Guid); p.Once = true; }
        }
        Merge();
        QuestGuide.LoadTargets();
        using var ld = JsonDocument.Parse(Open("loot.json"));
        foreach (var e in ld.RootElement.EnumerateArray())
        {
            var kind = e[1].GetString() ?? ""; double x = e[2].GetDouble(), y = e[3].GetDouble(), z = e[4].GetDouble();
            var p = new Pt { Guid = (int)e[0].GetInt64(), Kind = kind, Cat = kind.Contains("箱") ? "宝箱" : "发光物品", X = x, Y = y, Z = z, LX = x, LY = y, LZ = z, Area = e[5].GetString() ?? "", Random = true, Here = true }; p.Id = $"loot{p.Guid}"; p.Rep = p; p.Members.Add(p); Loot[p.Guid] = p;
        }
        Regions = JsonSerializer.Deserialize<List<Region>>(Open("maps/regions.json")) ?? new();
    }
    // 商人合并：同一个人在各剧情阶段的位置，或同一家店换了人
    static bool Same(Pt a, Pt b)
    {
        if (a.Cat != b.Cat || a.Area != b.Area) return false; double d = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        if (a.Npc) return a.Raw == b.Raw && d < 60 || a.Shop == b.Shop && d < 6; if (a.Cat == "宝箱") return d < 2.5; if (a.Cat == "上锁的门") return d < 2; if (a.Takeable) return a.Variant > 0 && b.Variant > 0 && a.Kind == b.Kind && d < 2; return d < 2;
    }
    static void Merge()
    {
        var reps = new List<Pt>(); foreach (var p in Points) { p.Rep = reps.FirstOrDefault(r => Same(r, p)); if (p.Rep == null) { p.Rep = p; reps.Add(p); } p.Rep.Members.Add(p); p.LX = p.X; p.LY = p.Y; p.LZ = p.Z; }
    }
    public static void ClearLive() { foreach (var p in Points) { p.Here = p.Absent = false; p.LX = p.X; p.LY = p.Y; p.LZ = p.Z; } }
    /// <summary>选出包含该坐标的最小区域。</summary>
    public static Region? Find(double x, double y, double z) => Regions.Where(r => r.Contains(x, z)).OrderBy(r => y >= r.Y0 - 15 && y <= r.Y1 + 15 ? 0 : 1).ThenBy(r => (r.X1 - r.X0) * (r.Z1 - r.Z0)).FirstOrDefault();

    // ---------- 生成底图（只在制作时运行：WickedMap.exe --bake nav.bin points.json 输出目录） ----------
    sealed class Nav { public double X, Y, Z, X1, Y1, Z1; public Point[] P = Array.Empty<Point>(); public double[] H = Array.Empty<double>(); public List<(int area, int[] v)> Poly = new(); }
    public static void Bake(string navFile, string pointsFile, string outDir)
    {
        var navs = new List<Nav>();
        using (var r = new BinaryReader(File.OpenRead(navFile)))
            for (int c = r.ReadInt32(); c > 0; c--)
            {
                r.ReadInt64(); var n = new Nav { X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle() }; int k = r.ReadInt32(); n.P = new Point[k]; n.H = new double[k];
                for (int i = 0; i < k; i++) { double x = r.ReadUInt16() / 64.0, y = r.ReadUInt16() / 64.0, z = r.ReadUInt16() / 64.0; n.P[i] = new(n.X + x, n.Z + z); n.H[i] = n.Y + y; }
                for (int q = r.ReadInt32(); q > 0; q--) { int a = r.ReadByte(); var v = new int[r.ReadByte()]; for (int i = 0; i < v.Length; i++) v[i] = r.ReadInt32(); n.Poly.Add((a, v)); }
                n.X1 = n.P.Max(p => p.X); n.Z1 = n.P.Max(p => p.Y); n.Y1 = n.H.Max(); navs.Add(n);
            }
        bool World(Nav n) => n.X > -400 && n.X1 < 760 && n.Z > -400 && n.Z1 < 760;
        var groups = new List<List<Nav>> { navs.Where(World).ToList() };
        foreach (var n in navs.Where(n => !World(n)))
        {
            var hit = groups.Skip(1).Where(g => g.Any(o => n.X < o.X1 && o.X < n.X1 && n.Z < o.Z1 && o.Z < n.Z1)).ToList();
            var ng = new List<Nav> { n }; foreach (var h in hit) { ng.AddRange(h); groups.Remove(h); } groups.Add(ng);
        }
        using var pd = JsonDocument.Parse(File.ReadAllBytes(pointsFile)); var pts = pd.RootElement.EnumerateArray().Select(e => (x: e.GetProperty("x").GetDouble(), z: e.GetProperty("z").GetDouble(), a: e.GetProperty("a").GetString() ?? "")).ToList();
        Directory.CreateDirectory(outDir); var regs = new List<Region>();
        for (int gi = 0; gi < groups.Count; gi++)
        {
            var g = groups[gi]; const double pad = 6; double x0 = g.Min(n => n.X) - pad, z0 = g.Min(n => n.Z) - pad, x1 = g.Max(n => n.X1) + pad, z1 = g.Max(n => n.Z1) + pad, s = gi == 0 ? 3.5 : 6;
            var name = pts.Where(p => p.x >= x0 && p.x <= x1 && p.z >= z0 && p.z <= z1).GroupBy(p => p.a).OrderByDescending(k => k.Count()).FirstOrDefault()?.Key ?? "";
            var hs = g.SelectMany(n => n.Poly.Where(p => p.area != 15).SelectMany(p => p.v).Select(i => n.H[i])).OrderBy(h => h).ToList(); double h0 = hs.Count > 0 ? hs[hs.Count / 50] : 0, h1 = Math.Max(h0 + 25, hs.Count > 0 ? hs[hs.Count * 49 / 50] : 1);
            Point T(Point p) => new((p.X - x0) * s, (z1 - p.Y) * s);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var all = g.SelectMany(n =>
                {
                    var cnt = new Dictionary<(int, int), int>(); foreach (var (a, v) in n.Poly) for (int i = 0; i < v.Length; i++) { int p = v[i], q = v[(i + 1) % v.Length]; var k = p < q ? (p, q) : (q, p); cnt[k] = cnt.GetValueOrDefault(k) + 1; }
                    return n.Poly.Select(p => (n, p.area, p.v, h: p.v.Average(i => n.H[i]), cnt));
                }).OrderBy(p => p.area == 15 ? 0 : 1).ThenBy(p => p.h);
                var edge = new Pen(new SolidColorBrush(Color.FromArgb(200, 18, 20, 22)), 1.4); edge.Freeze(); var water = new SolidColorBrush(Color.FromRgb(38, 66, 84)); water.Freeze();
                var ramp = Enumerable.Range(0, 65).Select(i => { double t = i / 64.0; var b = new SolidColorBrush(Color.FromRgb((byte)(66 + 128 * t), (byte)(76 + 106 * t), (byte)(68 + 78 * t))); b.Freeze(); var p = new Pen(b, 0.8); p.Freeze(); return (b, p); }).ToArray(); var wp = new Pen(water, 0.8); wp.Freeze();
                foreach (var (n, area, v, h, cnt) in all)
                {
                    var geo = new StreamGeometry(); using (var c = geo.Open()) { c.BeginFigure(T(n.P[v[0]]), true, true); c.PolyLineTo(v.Skip(1).Select(i => T(n.P[i])).ToList(), true, false); } geo.Freeze();
                    var (b, p) = ramp[(int)(Math.Clamp((h - h0) / (h1 - h0), 0, 1) * 64)]; dc.DrawGeometry(area == 15 ? water : b, area == 15 ? wp : p, geo);
                    if (area != 15) for (int i = 0; i < v.Length; i++) { int a = v[i], q = v[(i + 1) % v.Length]; if (cnt[a < q ? (a, q) : (q, a)] == 1) dc.DrawLine(edge, T(n.P[a]), T(n.P[q])); }
                }
            }
            var bmp = new RenderTargetBitmap((int)((x1 - x0) * s), (int)((z1 - z0) * s), 96, 96, PixelFormats.Pbgra32); bmp.Render(dv);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); var fn = $"r{gi:00}.png"; using (var f = File.Create(Path.Combine(outDir, fn))) enc.Save(f);
            regs.Add(new Region { File = fn, Name = gi == 0 ? "大世界" : name, X0 = x0, Z0 = z0, X1 = x1, Z1 = z1, Y0 = g.Min(n => n.Y), Y1 = g.Max(n => n.Y1), Scale = s });
        }
        File.WriteAllText(Path.Combine(outDir, "regions.json"), JsonSerializer.Serialize(regs, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}
