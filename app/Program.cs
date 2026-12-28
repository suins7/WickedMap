using System.Collections.Generic; using System; using System.IO; using System.Linq; using System.Threading; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging;
namespace WickedMap;

public static class Program
{
    [STAThread]
    public static int Main(string[] a)
    {
        if (a.Length >= 3 && a[0] == "--replace") return Updater.Replace(a);
        if (a.Length == 2 && a[0] == "--version") { Updater.Clean(); File.AppendAllText(a[1], $"现在是 {Updater.Current}\n"); return 0; }
        if (a.Length == 2 && a[0] == "--check-update") { System.Threading.Tasks.Task.Run(Updater.Check).Wait(); File.WriteAllText(a[1], $"{Updater.Current} {Updater.Status}"); return 0; }
        if (a.Length == 3 && a[0] == "--update-test") return Updater.Test(a);
        if (a.Length == 4 && a[0] == "--bake") { MapData.Bake(a[1], a[2], a[3]); return 0; }
        if (a.Length == 4 && a[0] == "--graph") { MapData.Load(); File.WriteAllText(a[3] + ".log", PathGraph.Build(a[1], a[2], a[3])); return 0; }
        if (a.Length == 2 && a[0] == "--probe") { using var l = new GameLink(); File.WriteAllText(a[1], l.Trace() + l.Probe(20)); return 0; }
        if (a.Length == 6 && a[0] == "--at") { PathGraph g; g = PathGraph.Open(a[1]); float N(int i) => float.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture); File.WriteAllText(a[5], g.Around(new(N(2), N(3), N(4)))); return 0; }
        if (a.Length == 4 && a[0] == "--widths") { PathGraph g; g = PathGraph.Open(a[1]); File.WriteAllText(a[3] + ".log", g.Widths(Collision.Load(a[2], Collision.Solid), a[3])); return 0; }
        if (a.Length == 3 && a[0] == "--compare")
        {
            MapData.Load(); PathGraph g; g = PathGraph.Open(a[1]); var me = new PathGraph.P3(176, 56.4f, 117.6f); var home = new PathGraph.P3(212, 43, 164); var marks = QuestGuide.AllMarks().ToList();
            var city = MapData.Points.Where(p => p.Area == "sacramentA" && (p.Npc || p.Takeable)).Where((_, i) => i % 9 == 0).Select(p => new PathGraph.P3((float)p.X, (float)p.Y, (float)p.Z)).ToList(); File.WriteAllText(a[2], g.Compare(marks.Select(m => (me, m)).Concat(city.Select(c => (home, c))))); return 0;
        }
        if (a.Length == 3 && a[0] == "--follow") { File.WriteAllText(a[2], QuestGuide.FollowTest(PathGraph.Open(a[1]), new(212, 43, 164), new(183, 65, 440), 14)); return 0; }
        if (a.Length == 4 && a[0] == "--faces") { MapData.Load(); var c = Collision.Load(a[1], Collision.Solid); var sb = new System.Text.StringBuilder(); foreach (var t in a[2].Split(';')) { var v = t.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); sb.AppendLine($"{t} {c.Faces(v[0], v[1] + 1, v[2])}"); } var h = new SortedDictionary<string, int>(); foreach (var q in MapData.Points.Where(q => q.Takeable || q.Npc)) { var (b, f) = c.Faces(q.X, q.Y + 1, q.Z); var k = $"{b}/{f}"; h[k] = h.GetValueOrDefault(k) + 1; if (b >= 4) sb.AppendLine($"{q.Cat} {q.X:0},{q.Y:0},{q.Z:0} {b}/{f}"); } sb.AppendLine(string.Join(" ", h.Select(k => $"{k.Key}:{k.Value}"))); File.WriteAllText(a[3], sb.ToString()); return 0; }
        if (a.Length == 6 && a[0] == "--questroutes") { MapData.Load(); PathGraph g; g = PathGraph.Open(a[1]); float N(int i) => float.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture); File.WriteAllText(a[5], QuestGuide.RouteTest(g, new(N(2), N(3), N(4)))); return 0; }
        if (a.Length == 7 && a[0] == "--check") { MapData.Load(); PathGraph g; g = PathGraph.Open(a[1]); float N(int i) => float.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture); File.WriteAllText(a[6], RouteCheck(g, Collision.Load(a[2], Collision.Solid), new(N(3), N(4), N(5)))); return 0; }
        if (a.Length == 2 && a[0] == "--body") { using var l = new GameLink(); File.WriteAllText(a[1], l.Body()); return 0; }
        if (a.Length == 2 && a[0] == "--quests") { MapData.Load(); using var l = new GameLink(); File.WriteAllText(a[1], l.QuestTest()); return 0; }
        if (a.Length == 2 && a[0] == "--dump") { using var l = new GameLink(); File.WriteAllText(a[1], l.Dump("")); return 0; }
        if (a.Length == 2 && a[0] == "--stable") { MapData.Load(); using var l = new GameLink(); File.WriteAllText(a[1], l.Stable()); return 0; }
        if (a.Length == 2 && a[0] == "--raw") { using var l = new GameLink(); File.WriteAllText(a[1], l.RawQuests()); return 0; }
        if (a.Length == 2 && a[0] == "--panel") { MapData.Load(); return PanelTest(a[1]); }
        if (a.Length == 2 && a[0] == "--accept") { MapData.Load(); File.WriteAllText(a[1], QuestGuide.AcceptTest()); return 0; }
        if (a.Length == 2 && a[0] == "--linked") { using var l = new GameLink(); File.WriteAllText(a[1], l.DumpLinked()); File.WriteAllText(a[1] + ".clock", l.ClockTest()); return 0; }
        if (a.Length == 2 && a[0] == "--heading") { using var l = new GameLink(); var sb = new System.Text.StringBuilder(); double px = 0, pz = 0; for (int i = 0; i < 400; i++) { if (l.Read(false) is { } q) { double dx = q.X - px, dz = q.Z - pz; if (i % 40 == 0 || Math.Sqrt(dx * dx + dz * dz) is > 0.15 and < 3) sb.AppendLine($"{q.X:0.00} {q.Z:0.00} 朝向 {q.Yaw * 180 / Math.PI:0} 移动方向 {Math.Atan2(dx, dz) * 180 / Math.PI:0} 距离 {Math.Sqrt(dx * dx + dz * dz):0.00}"); px = q.X; pz = q.Z; } else sb.AppendLine(l.Status); Thread.Sleep(100); } File.WriteAllText(a[1], sb.ToString()); return 0; }
        MapData.Load(); if (a.Length == 2 && a[0] == "--shots") return Shots(a[1]);
        if (a.Length == 2 && a[0] == "--npcs") return NpcTest(a[1]);
        if (a.Length == 4 && a[0] == "--collision")
        {   // 开发用：检查碰撞模型读得对不对：导航网格的每块地面下面应该就有模型
            var sw = System.Diagnostics.Stopwatch.StartNew(); var c = Collision.Load(a[1], _ => true); PathGraph g; g = PathGraph.Open(a[2]); File.WriteAllText(a[3], c.Info + $"\n载入 {sw.Elapsed.TotalSeconds:0.0} 秒\n" + g.GroundTest(c) + $"\n共 {sw.Elapsed.TotalSeconds:0.0} 秒"); return 0;
        }
        if (a.Length == 3 && a[0] == "--reach") { MapData.Load(); PathGraph g; g = PathGraph.Open(a[1]); File.WriteAllText(a[2], g.Reach(new(198.8f, 41.1f, 159.2f))); return 0; }
        if (a.Length == 4 && a[0] == "--probe")
        {   // 开发用：--probe collision.bin "x,y,z,x,y,z;…" 输出.txt，看两点之间的地面高度和阻挡
            var c = Collision.Load(a[1], Collision.Solid); c.Trace = true; var sb = new System.Text.StringBuilder(); foreach (var t in a[2].Split(';')) { var v = t.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); sb.AppendLine(t); for (int i = -2; i <= 12; i++) { float k = i / 10f, x = v[0] + (v[3] - v[0]) * k, z = v[2] + (v[5] - v[2]) * k, y = Math.Max(v[1], v[4]); sb.AppendLine($"  {k:0.0} ({x:0.0},{z:0.0}) 地面 {c.Ground(x, y, z, 1.6, 8):0.00} 头顶 {c.Ground(x, y + 6, z, 0, 5.5):0.0}"); } foreach (float h in new[] { .3f, .6f, .9f, 1.3f, 1.8f }) { double k = c.Ray(new(v[0], v[1] + h, v[2]), new(v[3], v[4] + h, v[5])); sb.AppendLine($"  离地 {h}：{k:0.00} {(k <= 1 ? c.What() : "")}"); } }
            File.WriteAllText(a[3], sb.ToString()); return 0;
        }
        if (a.Length == 9 && a[0] == "--route")
        {   // 开发用：--route path.bin 起点 xyz 终点 xyz 输出.txt，列出每一段的类型
            PathGraph g; g = PathGraph.Open(a[1]); float N(int i) => float.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture); var l = g.Find(new(N(2), N(3), N(4)), new(N(5), N(6), N(7)), null, out double len, out _); File.WriteAllText(a[8], l == null ? "没有路线" : $"{len:0} 米\n" + string.Join("\n", l.Select(x => $"{x.Kind} {x.A.X:0.0},{x.A.Y:0.0},{x.A.Z:0.0} -> {x.B.X:0.0},{x.B.Y:0.0},{x.B.Z:0.0}"))); return 0;
        }
        if (a.Length == 3 && a[0] == "--gates") return GateTest(a[1], a[2]);
        if (a.Length == 3 && a[0] == "--routes") return Routes(a[1], a[2]);
        if (a.Length > 1 && a[0].StartsWith("--") && a[0] is not ("--updated" or "--update-failed" or "--no-game")) return 2; // 开发参数写错时直接退出，不打开窗口
        using var one = new Mutex(true, "WickedMap.Single", out bool first); if (!first && a.Contains("--updated")) try { first = one.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }
        if (!first) { MessageBox.Show("小地图已经在运行，请看右下角托盘图标。", "恶意不息小地图"); return 1; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var w = new OverlayWindow(Settings.Load(), !a.Contains("--no-game"));
        using var tray = new System.Windows.Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = "恶意不息小地图", Visible = true, ContextMenuStrip = new() };
        tray.ContextMenuStrip.Items.Add("设置", null, (_, _) => w.OpenSettings()); tray.ContextMenuStrip.Items.Add("显示或隐藏", null, (_, _) => w.ToggleVisible()); tray.ContextMenuStrip.Items.Add("锁定或解锁", null, (_, _) => w.SetUnlocked(!w.Unlocked)); tray.ContextMenuStrip.Items.Add("退出", null, (_, _) => { w.Close(); app.Shutdown(); });
        if (a.Contains("--updated")) tray.ShowBalloonTip(5000, "恶意不息小地图", $"已更新到 {Updater.Current}", System.Windows.Forms.ToolTipIcon.Info); if (a.Contains("--update-failed")) tray.ShowBalloonTip(8000, "恶意不息小地图", "更新没有成功，仍在使用原来的版本", System.Windows.Forms.ToolTipIcon.Warning);
        System.Threading.Tasks.Task.Run(Updater.Clean);
        if (Updater.Enabled)
        {
            bool tip = false; tray.BalloonTipClicked += (_, _) => { if (tip) w.OpenSettings(); }; if (w.S.CheckUpdate) w.Dispatcher.InvokeAsync(async () => { await Updater.Check(); if (Updater.Latest is not { } n) return; if (w.S.AutoInstall && !a.Contains("--update-failed")) await w.Update(); else { tip = true; tray.ShowBalloonTip(8000, "恶意不息小地图", $"发现新版本 {n.Version}，点这里打开设置更新", System.Windows.Forms.ToolTipIcon.Info); } });
        }
        tray.DoubleClick += (_, _) => w.OpenSettings(); w.Show(); app.Run(); return 0;
    }
    /// <summary>开发用：逐个模拟“区域已加载，只有这一个商人编号在场”，确认地图上正好在它的位置显示。</summary>
    static int NpcTest(string outFile)
    {
        var sb = new System.Text.StringBuilder(); int bad = 0, n = 0; var set = new Settings(); var live = new System.Collections.Generic.Dictionary<string, bool>();
        foreach (var q in MapData.Points.Where(p => p.Npc).ToList())
        {
            var s = new GameLink.Snapshot { Full = true }; foreach (var p in MapData.Points) if (p.Area == q.Area && !p.Npc) s.Entities.Add(new(p.Guid, false)); s.Npcs.Add(new(q.Guid, true, q.X + 1, q.Y, q.Z)); var c = new Collector(); for (int i = 0; i < 8; i++) c.Update(set, s, live);
            var show = MapData.Points.Where(p => p.Npc && p.Area == q.Area && p.Rep == p && p.Here).ToList(); n++; bool ok = show.Count == 1 && !show[0].Absent && Math.Abs(show[0].LX - q.X - 1) < .01 && Math.Abs(show[0].LZ - q.Z) < .01; if (!ok) { bad++; sb.AppendLine($"不符 {q.Raw} {q.Guid} {show.Count}"); }
        }
        MapData.ClearLive(); var reps = MapData.Points.Where(p => p.Npc && p.Rep == p).ToList(); sb.Insert(0, $"商人编号 {n}，显示不对 {bad}，合并后图标 {reps.Count}\n"); foreach (var a in reps) foreach (var b in reps) if (string.CompareOrdinal(a.Id, b.Id) < 0 && a.Area == b.Area && Math.Abs(a.X - b.X) + Math.Abs(a.Z - b.Z) < 4) sb.AppendLine($"挨得很近 {a.Raw} {b.Raw} {a.X:0},{a.Z:0}");
        foreach (var a in reps.Where(p => p.Area.StartsWith("sacrament"))) sb.AppendLine($"城内 {a.Raw} {a.X:0},{a.Z:0} {a.Kind} 编号 {a.Members.Count}"); File.WriteAllText(outFile, sb.ToString()); return 0;
    }
    /// <summary>开发用：检查门的规则。每扇门从两侧各走一次，分别在关着和打开时寻路。</summary>
    static int GateTest(string graph, string outFile)
    {
        PathGraph g; g = PathGraph.Open(graph); var sb = new System.Text.StringBuilder(); var shut = new Gates.State { Quests = new() }; var open = new Gates.State { Quests = new() }; foreach (var a in Gates.All) foreach (var v in a.Variants) { open.Live[v.Guid] = true; shut.Live[v.Guid] = v.Open && a.Variants.All(x => x.Open); }
        var rs = Gates.Rules(shut); var ro = Gates.Rules(open); int bad = 0, seen = 0, off = 0;
        for (int i = 0; i < Gates.All.Count; i++)
        {
            var a = Gates.All[i]; if (a.Type > Gates.Type.Bridge) continue; double k = a.Type == Gates.Type.Bridge ? 1.5 : 2, far = a.Type == Gates.Type.Bridge ? 10 : 2; PathGraph.P3 P(double t) => new((float)(a.X + a.FX * t), (float)a.Y, (float)(a.Z + a.FZ * t)); var p = P(-k); var q = P(far);
            var one = Gates.All.Select((_, j) => j == i ? rs[i] : GateRule.Free).ToArray(); string S(PathGraph.P3 x, PathGraph.P3 y, GateRule[] r) { var l = g.Find(x, y, r, out double len, out var b); return l == null ? "无路线" : $"{len:0}米" + (b.Count > 0 ? "障碍" : ""); }
            string f1 = S(p, q, one), b1 = S(q, p, one), f0 = S(p, q, ro), b0 = S(q, p, ro); bool reach = f0 != "无路线" && double.Parse(f0.Split('米')[0]) < far + k + 12; if (!reach) off++; else { seen++; if (rs[i].Fwd != "" && f1 == f0 || rs[i].Back != "" && b1 == b0 || rs[i].Fwd == "" && f1 != f0 || rs[i].Back == "" && b1 != b0) { bad++; sb.Append("不符 "); } }
            sb.AppendLine($"{a.Type} {a.X:0},{a.Y:0},{a.Z:0} 规则[{rs[i].Fwd}|{rs[i].Back}] 开:{f0}/{b0} 关:{f1}/{b1}");
        }
        // 钥匙：逐把模拟没拿、在背包、开了门、拿走不在背包四种情况，核对状态和门的规则
        sb.AppendLine("背包读取：" + GameLink.BagTest()); int kb = 0; foreach (var k in Gates.KeyBoxes.Values)
        {
            Gates.State N(bool have, bool open, bool box) { var s = new Gates.State { Quests = new(), Items = new() }; if (have) s.Items[k.Id] = 1; s.Boxes[k.Box] = box; foreach (var v in k.Doors.SelectMany(d => d.Variants)) s.Saved[v.Guid] = open; return s; }
            var want = new[] { k.Conds.Length > 0 ? Gates.KeyState.NotYet : Gates.KeyState.There, Gates.KeyState.Have, Gates.KeyState.Used, Gates.KeyState.Missing, k.Doors.All(d => d.Variants.All(v => v.Open)) ? Gates.KeyState.Used : Gates.KeyState.Unknown }; var st = new[] { N(false, false, false), N(true, false, true), N(false, true, true), N(false, false, true), new Gates.State() }; var got = st.Select(s => Gates.StateOf(k, s)).ToArray(); bool ok = got.SequenceEqual(want) && k.Doors.Length > 0;
            foreach (var d in k.Doors) { var r = st.Select(s => Gates.Rule(d, s).Fwd).ToArray(); var c = Gates.Pass(d.Variants[0].Conds, st[0]) == false; if (!c && (!r[0].Contains("不在背包") || r[1].Contains("钥匙") || r[2] != "" || !r[3].Contains("不在背包") || want[4] == Gates.KeyState.Unknown && !r[4].Contains("需要钥匙"))) ok = false; }
            if (!ok) kb++; sb.AppendLine($"钥匙 {k.Box} 门 {k.Doors.Length} {(ok ? "符合" : "不符")} {string.Join(",", got)}");
        }
        sb.AppendLine($"没有拾取点的钥匙门：{string.Join(" ", Gates.All.Where(g => g.Key != 0 && !Gates.KeyBoxes.Values.Any(k => k.Id == g.Key)).Select(g => $"{g.X:0},{g.Y:0},{g.Z:0}"))}；钥匙图标 {MapData.Points.Count(p => p.Cat == "钥匙")}，上锁的门图标 {MapData.Points.Count(p => p.Cat == "上锁的门" && p.Rep == p)}，图标没对上门的 {MapData.Points.Count(p => p.Cat == "上锁的门" && !Gates.DoorOf.ContainsKey(p.Guid))}，钥匙不符 {kb}");
        sb.Insert(0, $"可走通的门 {seen}，规则不符 {bad}，门口没有相邻地面 {off}\n"); File.WriteAllText(outFile, sb.ToString()); return 0;
    }
    /// <summary>开发用：从一个位置出发，对去各处的完整路线每 0.25 米核对一次脚下有没有地面、身前有没有东西挡着。</summary>
    static string RouteCheck(PathGraph g, Collision c, PathGraph.P3 me)
    {
        c.Trace = true; Collision.Skip = true; var sb = new System.Text.StringBuilder(); int routes = 0, clean = 0, none = 0, legs = 0, buried = 0; double total = 0, hitN = 0; var seen = new HashSet<(int, int, int)>(); foreach (var p in MapData.Points.Where((p, i) => (p.Takeable || p.Npc) && i % 23 == 0))
        {
            var l = g.Find(me, new((float)p.X, (float)p.Y, (float)p.Z), out double len); if (l == null) { none++; continue; } routes++; bool ok = true; foreach (var s in l)
            {
                double d = Math.Sqrt(Math.Pow(s.A.X - s.B.X, 2) + Math.Pow(s.A.Z - s.B.Z, 2)); if (s.Kind != PathGraph.Kind.Walk || d < .05) continue; int m = Math.Max(1, (int)(d / .25)); double y = double.NaN; { var (fb, ff) = c.Faces((s.A.X + s.B.X) / 2, (s.A.Y + s.B.Y) / 2 + 1, (s.A.Z + s.B.Z) / 2); legs++; if (fb >= 5 && ff * 3 <= fb) { buried++; sb.AppendLine($"在岩石里 {(s.A.X + s.B.X) / 2:0.0},{(s.A.Y + s.B.Y) / 2:0.0},{(s.A.Z + s.B.Z) / 2:0.0}"); } } PathGraph.P3 q = default; for (int i = 0; i <= m; i++)
                {
                    float t = (float)i / m, x = s.A.X + (s.B.X - s.A.X) * t, z = s.A.Z + (s.B.Z - s.A.Z) * t, h = s.A.Y + (s.B.Y - s.A.Y) * t; double n = double.IsNaN(y) ? c.Ground(x, h, z, 1, 2) : c.Ground(x, y, z, .7, .7); if (double.IsNaN(n)) { y = n; continue; }
                    var w = new PathGraph.P3(x, (float)n, z); if (!double.IsNaN(y) && Math.Abs(n - h) < .7) { total++; if (!c.Clear(new(q.X, q.Y + .8f, q.Z), new(w.X, w.Y + .8f, w.Z)) || !c.Clear(new(q.X, q.Y + 1.3f, q.Z), new(w.X, w.Y + 1.3f, w.Z))) { hitN++; ok = false; if (seen.Add(((int)x, (int)n, (int)z))) sb.AppendLine($"碰到 {x:0.0},{n:0.0},{z:0.0} 路线高度 {h:0.0} {c.What()}"); } } y = n; q = w;
                }
            }
            if (ok) clean++;
        }
        return $"路线 {routes}，全程没有碰到东西 {clean}，没有路线 {none}；核对 {total} 处，碰到 {hitN} 处，不同位置 {seen.Count}；步行段 {legs}，在岩石里 {buried}\n" + sb;
    }
    /// <summary>开发用：在各低语点之间批量寻路，检查成功率、用时和路线是否落在可走地面上。</summary>
    static int Routes(string graph, string outFile)
    {
        var sb = new System.Text.StringBuilder(); var sw = System.Diagnostics.Stopwatch.StartNew(); PathGraph g; g = PathGraph.Open(graph); sb.AppendLine($"载入 {sw.ElapsedMilliseconds} ms {g.Info}"); var bl = g.Blocks();
        var ps = MapData.Points.Where(p => p.Cat == "低语点").ToList(); int ok = 0, n = 0, bad = 0, samples = 0; double worst = 0; foreach (var p in ps) sb.AppendLine($"{ps.IndexOf(p)} {p.X:0},{p.Y:0},{p.Z:0} 块 {(g.Locate(p.X, p.Y, p.Z, 6, out var lp) is >= 0 and var li ? bl[li] : -1)} 高差 {lp.Y - p.Y:0.0}");
        sb.AppendLine("主城区域任务对象分块：" + string.Join(" ", MapData.Points.Where(p => p.Cat is "商人" or "篝火" or "宝箱" or "Boss门").GroupBy(p => g.Locate(p.X, p.Y, p.Z, 6, out _) is >= 0 and var q ? bl[q] : -1).OrderByDescending(x => x.Count()).Select(x => $"{x.Key}:{x.Count()}")));
        for (int i = 0; i < ps.Count; i++) for (int j = 0; j < ps.Count; j += 3) if (i != j)
                {
                    n++; sw.Restart(); var r = g.Find(new((float)ps[i].X, (float)ps[i].Y, (float)ps[i].Z), new((float)ps[j].X, (float)ps[j].Y, (float)ps[j].Z), out double len); worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds); if (r == null) { sb.AppendLine($"{i}->{j} 无路线"); continue; } ok++;
                    double air = Math.Sqrt(Math.Pow(ps[i].X - ps[j].X, 2) + Math.Pow(ps[i].Z - ps[j].Z, 2)); int b0 = 0, s0 = 0; foreach (var l in r) if (l.Kind == PathGraph.Kind.Walk) for (double t = .25; t < 1; t += .25) { s0++; double x = l.A.X + (l.B.X - l.A.X) * t, y = l.A.Y + (l.B.Y - l.A.Y) * t, z = l.A.Z + (l.B.Z - l.A.Z) * t; if (g.Locate(x, y, z, .6, out _) < 0) b0++; }
                    bad += b0; samples += s0; sb.AppendLine($"{i}->{j} 直线 {air:0} 路线 {len:0} 段 {r.Count} 离地 {b0}/{s0} " + string.Join(" ", r.GroupBy(l => l.Kind).Where(k => k.Key != PathGraph.Kind.Walk).Select(k => $"{k.Key}={k.Count()}")));
                }
        sb.Insert(0, $"成功 {ok}/{n}，最慢 {worst:0} ms，离开可走地面的取样 {bad}/{samples}\n"); File.WriteAllText(outFile, sb.ToString()); return 0;
    }
    /// <summary>离屏渲染几张画面用于检查，不显示窗口。</summary>
    /// <summary>开发用：用真实存档填充任务面板，检查显示、点选和焦点交接（窗口在屏幕外，不操作真实鼠标和前台窗口）。</summary>
    static int PanelTest(string dir)
    {
        Directory.CreateDirectory(dir); var sb = new System.Text.StringBuilder(); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var o = new OverlayWindow(new Settings { Size = 296, Zoom = 3.8, IconSize = 21.9, ShowNewQuests = true }, false) { Left = -9000, Top = 100 }; o.Show();
        void Pump(int ms) { var f = new System.Windows.Threading.DispatcherFrame(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); System.Windows.Threading.Dispatcher.PushFrame(f); }
        void Png(string n, Window w) { w.UpdateLayout(); var e = (FrameworkElement)w.Content; var b = new RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(e); var c = new PngBitmapEncoder(); c.Frames.Add(BitmapFrame.Create(b)); using var s = File.Create(Path.Combine(dir, n + ".png")); c.Save(s); }
        int step = 0; var fake = QuestGuide.Sample(3); GameLink.Snapshot Fake() => new() { X = 176 + step++ % 2 * 2, Y = 56.4, Z = 117.6, Full = true, Quest = new(), Gate = new() { Quests = new(fake) } };
        void Feed(int n = 6) { for (int i = 0; i < n; i++) { o.OnSnapshot(o.Link.Read() ?? Fake(), ""); Pump(250); } } string Now() => o.Quest.Route is { } r ? $"{r.Target.Title} 直线 {r.Length:0} 米" : "没有路线";
        Feed(); o.Panel.Toggle(true); Pump(100); o.Panel.Place(); Pump(50); sb.AppendLine($"自动 → {Now()}；小地图 {o.Left},{o.Top} 面板 {o.Panel.Left},{o.Panel.Top} {o.Panel.ActualWidth}x{o.Panel.ActualHeight}"); Png("panel", o.Panel); Png("map-auto", o);
        foreach (var e in o.Quest.Entries.ToList()) { o.Panel.Choose(e.Id); Feed(5); sb.AppendLine($"选 {e.Title} → {Now()} {(o.Quest.Route?.Target.Quest == e.Id ? "对" : "不对")}"); if (e.Id == o.Quest.Entries[^1].Id) { Png("map-pick", o); o.Panel.Toggle(true); Pump(100); Png("panel-pick", o.Panel); } }
        o.Panel.Choose(""); Feed(4); for (int i = 0; i < 8; i++) { o.OnSnapshot(Fake(), ""); Pump(i * 7); o.Panel.Choose(QuestGuide.Off); bool now = o.Map.Route == null; o.OnSnapshot(Fake(), ""); Pump(700); o.OnSnapshot(Fake(), ""); sb.AppendLine($"{(now && o.Quest.Route == null && o.Map.Route == null && o.Quest.Targets.Count > 0 ? "通过" : "失败")} 改成不指引，箭头马上消失也不再出现，任务标记还在"); if (i < 7) { o.Panel.Choose(""); var sw = System.Diagnostics.Stopwatch.StartNew(); while (o.Map.Route == null && sw.ElapsedMilliseconds < 8000) { o.OnSnapshot(Fake(), ""); Pump(50); } sb.AppendLine($"{(o.Map.Route != null ? "通过" : "失败")} 改回自动后重新出现箭头，用时 {sw.ElapsedMilliseconds} ms"); } }
        Png("map-off", o); o.Panel.Toggle(true); Pump(100); Png("panel-off", o.Panel); o.Panel.Toggle(false); Pump(50); Png("icon-off", o.Panel);
        o.Panel.Choose(""); Feed(12); sb.AppendLine($"恢复自动 → {Now()}"); o.Panel.Toggle(false); Pump(50); Png("icon", o.Panel);
        // 焦点交接：用假的前台窗口和鼠标位置
        var game = (IntPtr)777; var front = game; bool held = false; Point? cur = new Point(0, 0); int me = Environment.ProcessId; var g = new FocusGuard(o) { IsGame = p => p == 1, Front = () => (front, front == game ? 1 : front == (IntPtr)888 ? 2 : me), Cursor = () => cur, Held = () => held, Raise = h => { front = h; return true; }, Valid = _ => true };
        var center = o.Map.PointToScreen(new Point(148, 148)); var corner = o.Map.PointToScreen(new Point(3, 3)); var root = (System.Windows.Controls.Panel)o.Panel.Content; var ic = root.Children.OfType<System.Windows.Controls.Border>().First(b => b.Width == 40); var icon = ic.PointToScreen(new Point(20, 20)); var none = new Point(center.X, center.Y + 2000);
        void T(string n, bool want) { for (int i = 0; i < 12; i++) { g.Tick(); System.Threading.Thread.Sleep(15); } bool got = front != game && front != (IntPtr)888; sb.AppendLine($"{(got == want ? "通过" : "失败")} {n}"); }
        cur = none; T("鼠标在别处，焦点留在游戏", false); cur = center; T("解锁后移到地图上，接过焦点", true); held = true; cur = none; T("拖动时移出地图，先不还", true); held = false; T("松开后还给游戏", false); cur = corner; T("圆形地图的四角不算", false); held = true; cur = center; T("按着鼠标划过时不接管", false); held = false; T("松开后接管", true); cur = none; T("移开后还给游戏", false);
        o.SetUnlocked(false); cur = center; T("锁定后地图不接管", false); cur = icon; T("锁定后任务图标仍可点", true); cur = none; T("离开图标还给游戏", false); cur = icon; g.Tick(); System.Threading.Thread.Sleep(20); g.Tick(); cur = none; bool brief = front == game; T("快速划过图标不接管", false); if (!brief) sb.AppendLine("失败 划过时短暂接管");
        front = (IntPtr)888; cur = icon; for (int i = 0; i < 12; i++) { g.Tick(); System.Threading.Thread.Sleep(15); } sb.AppendLine((front == (IntPtr)888 ? "通过" : "失败") + " 前台是别的程序时不抢"); front = game; o.S.GuardMouse = false; T("设置里关掉后不接管", false);
        // 锁定后鼠标停在图标上也要有说明
        {
            o.Panel.Choose(QuestGuide.Off); o.SetUnlocked(false); Pump(60); var m = o.Map; Pt? hit = null; Point at = default; Point? mouse = null; o.Mouse = () => mouse; var c0 = m.PointToScreen(new Point(148, 148));
            for (int y = 60; y < 236 && hit == null; y += 4) for (int x = 60; x < 236 && hit == null; x += 4) { mouse = m.PointToScreen(new Point(x, y)); o.HoverTick(); System.Threading.Thread.Sleep(1); if (x % 40 == 0) System.Threading.Thread.Sleep(1); if (m.Peek(new Point(x, y)) is { } f) { hit = f; at = mouse.Value; } }
            void H(string n, bool ok) => sb.AppendLine($"{(ok ? "通过" : "失败")} {n}"); void Tick(int ms) { for (int i = 0; i < ms / 25; i++) { o.HoverTick(); Pump(25); } }
            H("锁定后的测试图标 " + hit?.Cat, hit != null); mouse = null; Tick(50); mouse = at; o.HoverTick(); H("划过时不闪出说明", m.Hover == null); Tick(250); H("停在图标上显示说明", m.Hover == hit); Png("map-locked-hover", o); mouse = none; Tick(50); H("移开后说明消失", m.Hover == null); mouse = at; Tick(250); mouse = null; Tick(50); H("游戏隐藏鼠标时说明消失", m.Hover == null);
            // 说明在小地图外面，选定的一侧放不下时换边
            var tip = o.Tip; Rect area = default; tip.Area = () => area; mouse = at; Tick(300); var map = new Rect(o.Left, o.Top + 32, o.S.Size, o.S.Size);
            foreach (var u in new[] { false, true }) foreach (TipSide side in Enum.GetValues<TipSide>())
            {
                if (o.Unlocked != u) { o.SetUnlocked(u); } m.Hover = hit; m.InvalidateVisual(); area = new(o.Left - 1000, o.Top - 1000, 2300, 2300); o.S.TipSide = side; o.Apply(); Pump(80); Rect R() => new(tip.Left, tip.Top, tip.ActualWidth, tip.ActualHeight); var pr = new Rect(o.Panel.Left, o.Panel.Top, o.Panel.ActualWidth, o.Panel.ActualHeight); var whole = u ? new Rect(o.Left, o.Top, o.S.Size, o.S.Size + 32) : map;
                H($"{(u ? "解锁" : "锁定")} {side}：在选定一侧，不挡地图和任务图标 {R()}", tip.IsVisible && tip.Used == side && !R().IntersectsWith(whole) && !R().IntersectsWith(pr));
                area = side switch { TipSide.Top => new(area.X, whole.Top - 10, 2300, 2300), TipSide.Bottom => new(area.X, area.Y, 2300, map.Bottom + 10 - area.Y), TipSide.Left => new(Math.Min(map.Left, pr.Left) - 10, area.Y, 2300, 2300), _ => new(area.X, area.Y, Math.Max(map.Right, pr.Right) + 10 - area.X, 2300) }; tip.Place(); H($"{(u ? "解锁" : "锁定")} {side} 放不下时换到 {tip.Used}", (int)tip.Used == ((int)side ^ 1) && !R().IntersectsWith(whole));
            }
            Png("tip", tip); o.SetUnlocked(false); mouse = null; Tick(100); H("移开后说明窗口隐藏", !tip.IsVisible); mouse = at; Tick(300); H("再停上去又出现", tip.IsVisible); o.Hide(); Pump(80); H("小地图隐藏时说明也隐藏", !tip.IsVisible); o.Show(); Pump(80);
            mouse = at; Tick(250); o.SetUnlocked(true); H("解锁时清掉旧说明", m.Hover == null); o.HoverTick(); H("解锁后不走这条路", m.Hover == null); int ex = o.ClickThrough(); o.SetUnlocked(false); H("锁定后鼠标仍然穿过小地图", ex == 0 && o.ClickThrough() != 0);
        }
        File.WriteAllText(Path.Combine(dir, "panel.txt"), sb.ToString()); app.Shutdown(); return 0;
    }
    static int Shots(string dir)
    {
        Directory.CreateDirectory(dir); var world = MapData.Regions[0];
        void Shot(string n, Action<MapView> f)
        {
            var v = new MapView { Region = world, CX = 200, CZ = 160, S = new Settings { Size = 420, Zoom = 4 } }; f(v); v.Width = v.Height = v.S.Size; v.Measure(new Size(v.Width, v.Width)); v.Arrange(new Rect(0, 0, v.Width, v.Width)); v.InvalidateVisual(); v.UpdateLayout();
            var b = new RenderTargetBitmap((int)v.Width, (int)v.Width, 96, 96, PixelFormats.Pbgra32); b.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var o = File.Create(Path.Combine(dir, n + ".png")); e.Save(o);
        }
        using (var l = new GameLink()) if (l.Read() is { } snap)
        {
            var st = new Settings { Zoom = 4, Size = 420, Collected = CollectedMode.Dim }; var live = new System.Collections.Generic.Dictionary<string, bool>(); var col = new Collector(); var sw0 = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 10; i++) { if (l.Read() is { } q) snap = q; col.Update(st, snap, live); }
            File.WriteAllText(Path.Combine(dir, "live.txt"), "随机战利品 " + string.Join(" ", MapData.Spawned.Values.Select(p => $"{p.Kind}@{p.X},{p.Z}:{(p.Opened ? "已开" : "未开")}")) + "\n门 " + string.Join(" ", MapData.Points.Where(p => p.Cat == "上锁的门" && live.ContainsKey(p.Id)).Select(p => $"{p.X},{p.Z}:{(live[p.Id] ? "开" : "关")}")) + $"\n每次 {sw0.ElapsedMilliseconds / 10.0} ms，确认 {live.Count}，已无 {live.Values.Count(v => v)}，商人 {string.Join(" ", MapData.Points.Where(p => p.Npc && p.Rep == p && (p.Here || p.Absent || p.Area == "sacramentA")).Select(p => $"{p.Raw}:{(p.Here ? "在场" : p.Absent ? "没有" : "大概")}@{p.LX:0},{p.LZ:0}"))}，记录 {st.Taken.Count}\n" + string.Join("\n", MapData.Points.Where(p => live.TryGetValue(p.Id, out var g) && g && p.Variant == 0).Select(p => $"{p.Cat} {p.Raw} {p.X} {p.Z}")));
            var lq = new QuestGuide(); lq.SetTargets(snap.Quest, snap.Gate, snap.QuestNpcs, snap.X, snap.Z, true); lq.Update(snap.X, snap.Y, snap.Z, "", snap.Gate); System.Threading.Thread.Sleep(3000); lq.Update(snap.X, snap.Y, snap.Z, "", snap.Gate);
            foreach (var (sn, z) in new[] { ("live-quest", 3.789), ("live-quest-wide", 1.2) }) Shot(sn, v => { v.S = new Settings { Zoom = z, Size = 296, IconSize = 21.9, ShowNewQuests = true }; v.LiveGone = live; v.Gate = snap.Gate; v.Quests = lq.Targets; v.Route = lq.Route; v.HasPlayer = true; v.PX = v.CX = snap.X; v.PZ = v.CZ = snap.Z; v.PY = snap.Y; v.Yaw = snap.Yaw; v.Region = MapData.Find(snap.X, snap.Y, snap.Z); });
            Shot("live", v => { v.S = st; v.LiveGone = live; v.HasPlayer = true; v.PX = v.CX = snap.X; v.PZ = v.CZ = snap.Z; v.PY = snap.Y; v.Yaw = snap.Yaw; v.Region = MapData.Find(snap.X, snap.Y, snap.Z); });
        }
        var g = PathGraph.Load(MapData.Open("path.bin")); g.LoadWidths(MapData.Open("path.wid"));
        void Quest(MapView v, double tx, double ty, double tz, Gates.State? gs = null, double py = double.NaN) { var t = new QuestTarget("t", QuestKind.Objective, tx, ty, tz, true); var t2 = new QuestTarget("u", QuestKind.TurnIn, v.CX + 25, 45, v.CZ + 20, true); g.Locate(v.CX, !double.IsNaN(py) ? py : gs == null ? 45 : ty, v.CZ, 40, out var at); v.HasPlayer = true; v.PX = v.CX = at.X; v.PZ = v.CZ = at.Z; v.PY = at.Y; v.Yaw = .8; v.Region = MapData.Find(at.X, at.Y, at.Z); var l = g.Find(at, new((float)tx, (float)ty, (float)tz), Gates.Rules(gs ?? new()), out double len, out var bl); v.Quests = new() { t, t2 }; v.Route = new(t, l, l == null ? Math.Sqrt((tx - at.X) * (tx - at.X) + (tz - at.Z) * (tz - at.Z)) : len, bl); }
        Shot("bounty", v => { v.CX = 238; v.CZ = 160; v.Offers = MapData.BountyIds; });
        Shot("vendors", v => { v.CX = 200; v.CZ = 178; v.S.Zoom = 4; foreach (var c in MapData.Styles.Keys) if (c != "商人") v.S.Hidden.Add(c); v.Hover = MapData.Points.First(p => p.Raw == "npcWhittacker" && p.Rep == p); });
        var ks = Gates.KeyBoxes.Values.First(k => k.Box == 139066641); var kd = ks.Doors[0]; var kp = MapData.Points.First(p => p.Guid == ks.Box); var dp = MapData.Points.First(p => p.Cat == "上锁的门" && Gates.DoorOf[p.Guid] == kd).Rep!;
        Shot("key-hover", v => { v.CX = kp.X; v.CZ = kp.Z; v.S.Zoom = 4; v.Gate = new() { Quests = new(), Items = new() }; v.Hover = kp; }); Shot("key-door", v => { v.CX = kd.X; v.CZ = kd.Z; v.S.Zoom = 4; v.Gate = new() { Quests = new(), Items = new() { [ks.Id] = 1 } }; v.Hover = dp; });
        kd = Gates.KeyBoxes[868242460].Doors[0]; Shot("key-route", v => { v.CX = kd.X - kd.FX * 5; v.CZ = kd.Z - kd.FZ * 5; v.S.Zoom = 5; v.Gate = new() { Quests = new(), Items = new() }; Quest(v, kd.X + kd.FX * 4, kd.Y, kd.Z + kd.FZ * 4, v.Gate); });
        foreach (var (sn, sx, sy, sz) in new[] { ("bastion-a", 203.0, 41.0, 159.0), ("bastion-b", 187.2, 58.2, -50.0), ("bastion-c", 252.5, 80.7, 175.2), ("bastion-d", 151.0, 49.0, 109.0) }) Shot(sn, v => { v.S.Zoom = 4; v.CX = 176; v.CZ = 117.6; Quest(v, sx, sy, sz, null, 56.4); });
        foreach (var (rn, ax, ay, az, bx, by, bz, zm) in new[] { ("r1", 175.7, 47.4, 134.9, 44.0, 10.7, 88.4, 3.5), ("r2", 212.0, 43.0, 164.0, 252.0, 81.0, 175.0, 5.0), ("r3", 212.0, 43.0, 164.0, 183.0, 65.0, 440.0, 2.0), ("r4", 212.0, 43.0, 164.0, 367.0, 52.0, 199.0, 3.0) }) foreach (bool old in new[] { false, true }) { PathGraph.Plain = old; Shot("way-" + rn + (old ? "-old" : ""), v => { v.S.Shape = MapShape.Square; v.S.Size = 760; v.S.IconSize = 10; foreach (var c in MapData.Styles.Keys) v.S.Hidden.Add(c); v.S.Zoom = zm; v.CX = ax; v.CZ = az; Quest(v, bx, by, bz, null, ay); v.CX = (ax + bx) / 2; v.CZ = (az + bz) / 2; }); PathGraph.Plain = false; }
        Shot("quest-near", v => { v.CX = 200; v.CZ = 215; Quest(v, 226, 47, 151); }); Shot("quest-far", v => { v.S.Shape = MapShape.Square; v.S.Zoom = 3; v.CX = 100; v.CZ = 90; Quest(v, 268, 42, -107); }); Shot("quest-region", v => { v.CX = 75; v.CZ = 130; Quest(v, -87, 38, -1104); }); Shot("quest-gate", v => { v.S.Zoom = 5; v.CX = 318 - 6 * (Gates.All.First(g => g.Variants.Any(d => d.Guid == -1184764506)) is var gt ? gt.FX : 0); v.CZ = 194 - 6 * gt.FZ; Quest(v, 318 + 6 * gt.FX, 61, 194 + 6 * gt.FZ, new Gates.State { Quests = new() }); }); Shot("quest-overview", v => { v.S.Shape = MapShape.Square; v.S.Size = 900; v.S.Zoom = 1.3; v.S.IconSize = 8; v.CX = 200; v.CZ = 215; Quest(v, 482, 118, 458); v.CX = 330; v.CZ = 330; });
        void Me(MapView v) { v.HasPlayer = true; v.PX = v.CX; v.PZ = v.CZ; v.PY = 45; v.Yaw = 0.8; }
        Shot("circle", Me); Shot("square-rotated", v => { v.S.Shape = MapShape.Square; v.S.RotateWithPlayer = true; v.CX = 90; v.CZ = -60; Me(v); }); Shot("overview", v => { v.S.Shape = MapShape.Square; v.S.Size = 900; v.S.Zoom = 1; v.S.IconSize = 8; v.CX = 230; v.CZ = 160; });
        Shot("dim-hover", v => { v.S.Collected = CollectedMode.Dim; v.CX = 90; v.CZ = -60; Me(v); foreach (var p in MapData.Points.Where(p => p.Takeable).Where((_, i) => i % 2 == 0)) v.S.Taken[p.Id] = DateTime.UtcNow.AddMinutes(-20); v.Hover = MapData.Points.Where(p => p.Takeable).OrderBy(p => Math.Abs(p.X - 95) + Math.Abs(p.Z + 65)).First(); });
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var ow = new OverlayWindow(new Settings { Left = 0, Top = 0 }, false) { Left = -9000 }; ow.Show(); var sw = new SettingsWindow(ow) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = 0, Height = 1150 }; sw.Show();
        foreach (var (n, win) in new (string, Window)[] { ("overlay", ow), ("settings", sw) }) { win.UpdateLayout(); win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); var fe = (FrameworkElement)win.Content; var b = new RenderTargetBitmap((int)fe.ActualWidth, (int)fe.ActualHeight, 96, 96, PixelFormats.Pbgra32); var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, fe.ActualWidth, fe.ActualHeight)); dc.DrawRectangle(new VisualBrush(fe), null, new Rect(0, 0, fe.ActualWidth, fe.ActualHeight)); } b.Render(dv); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var o = File.Create(Path.Combine(dir, n + ".png")); e.Save(o); }
        File.WriteAllText(Path.Combine(dir, "hotkeys.txt"), ow.HotkeyProblem); app.Shutdown(); return 0;
    }
}
