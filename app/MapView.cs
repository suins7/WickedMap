using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Windows; using System.Windows.Input; using System.Windows.Media;
namespace WickedMap;

/// <summary>地图画面：底图、点位、玩家箭头。坐标约定：世界 X 向右、Z 向上。</summary>
public sealed class MapView : FrameworkElement
{
    public Settings S = new(); public Region? Region; public double CX, CZ, PX, PY, PZ, Yaw; public bool HasPlayer, Follow = true, Unlocked; public string Note = "";
    public List<QuestTarget> Quests = new(); public QuestRoute? Route; public HashSet<int> Offers = new(); public event Action? Changed; public Pt? Hover;
    static readonly Typeface Face = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    readonly Dictionary<string, (Brush fill, Brush dim, FormattedText text)> _icon = new(); double _iconSize; Point _down; double _dx, _dz; bool _drag, _press;
    static readonly Pen Dark = F(new Pen(new SolidColorBrush(Color.FromArgb(220, 15, 16, 18)), 1.2)), Dash = F(new Pen(Brushes.White, 1.2) { DashStyle = new DashStyle(new double[] { 2, 1.6 }, 0) }), Rim = F(new Pen(new SolidColorBrush(Color.FromArgb(230, 196, 172, 120)), 2)), Sel = F(new Pen(Brushes.White, 1.6));
    static readonly Brush Back = F(new SolidColorBrush(Color.FromRgb(20, 22, 25))), Tip = F(new SolidColorBrush(Color.FromArgb(225, 18, 20, 23))), SpotA = F(new SolidColorBrush(Color.FromArgb(150, 255, 176, 32))), SpotB = F(new SolidColorBrush(Color.FromArgb(150, 255, 227, 110))), Me = F(new SolidColorBrush(Color.FromRgb(255, 246, 214)));
    static T F<T>(T f) where T : Freezable { f.Freeze(); return f; }
    double Rot => S.RotateWithPlayer && HasPlayer && Follow ? -Yaw : S.Turn * Math.PI / 180;
    /// <summary>已加载区域里由游戏直接确认的状态：true 为已采集或当前不存在。</summary>
    public Dictionary<string, bool> LiveGone = new();

    /// <summary>最近一次完整扫描读到的门、任务和背包状态。</summary>
    public Gates.State Gate = new();
    static Gates.KeyInfo? KeyOf(Pt p) => p.Cat == "钥匙" ? Gates.KeyBoxes.GetValueOrDefault(p.Guid) : null;
    static Gates.Gate? DoorOf(Pt p) => p.Cat == "上锁的门" ? Gates.DoorOf.GetValueOrDefault(p.Guid) : null;
    Gates.KeyState KeyNow(Pt p) => KeyOf(p) is { } k ? Gates.StateOf(k, Gate) : Gates.KeyState.Unknown;
    static Pt? KeyPt(long id) => id == 0 ? null : MapData.Points.Find(p => KeyOf(p)?.Id == id);
    public bool IsTaken(Pt p, out double left)
    {
        left = 0; if (p.Random) return p.Opened; if (!p.Takeable) return false; if (S.AutoCollect && KeyNow(p) is Gates.KeyState.Have or Gates.KeyState.Used or Gates.KeyState.Missing) return true; if (LiveGone.TryGetValue(p.Id, out var gone)) return gone; if (p.Cat == "上锁的门" && p.Members.Exists(q => Gate.Saved.GetValueOrDefault(q.Guid))) return true; if (!S.Taken.TryGetValue(p.Id, out var t)) return false; if (p.Once || p.Cat is "关键道具" or "钥匙") return true;
        left = S.RespawnMinutes - (DateTime.UtcNow - t).TotalMinutes; if (left > 0) return true; S.Taken.Remove(p.Id); return false;
    }
    public bool Shown(Pt p) => p.Rep == p && !p.Absent && !S.Hidden.Contains(p.Cat) && !(S.Collected == CollectedMode.Hide && IsTaken(p, out _));
    Point ToScreen(double x, double z)
    {
        double dx = (x - CX) * S.Zoom, dy = -(z - CZ) * S.Zoom, c = Math.Cos(Rot), s = Math.Sin(Rot); return new(ActualWidth / 2 + dx * c - dy * s, ActualHeight / 2 + dx * s + dy * c);
    }
    bool Inside(Point p, double m) => S.Shape == MapShape.Square ? p.X > -m && p.Y > -m && p.X < ActualWidth + m && p.Y < ActualHeight + m : (p - new Point(ActualWidth / 2, ActualHeight / 2)).Length < ActualWidth / 2 + m;
    FormattedText Text(string s, double size, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 10) return; var ctr = new Point(w / 2, h / 2);
        Geometry clip = S.Shape == MapShape.Circle ? new EllipseGeometry(ctr, w / 2 - 1, h / 2 - 1) : new RectangleGeometry(new Rect(1, 1, w - 2, h - 2), 8, 8);
        dc.PushClip(clip); dc.DrawRectangle(Back, null, new Rect(0, 0, w, h));
        if (Region != null)
        {
            var m = new TransformGroup(); m.Children.Add(new RotateTransform(Rot * 180 / Math.PI, w / 2, h / 2)); dc.PushTransform(m);
            dc.DrawImage(Region.Image, new Rect(w / 2 + (Region.X0 - CX) * S.Zoom, h / 2 - (Region.Z1 - CZ) * S.Zoom, (Region.X1 - Region.X0) * S.Zoom, (Region.Z1 - Region.Z0) * S.Zoom)); dc.Pop();
        }
        double r = S.IconSize / 2; if (_iconSize != S.IconSize) { _icon.Clear(); _iconSize = S.IconSize; }
        if (S.ShowLootSpots && Region != null) foreach (var p in MapData.Loot.Values) { if (MapData.Spawned.ContainsKey(p.Guid) || S.Hidden.Contains(p.Cat) || !Region.Contains(p.X, p.Z)) continue; var q = ToScreen(p.X, p.Z); if (Inside(q, 4)) dc.DrawEllipse(p.Cat == "宝箱" ? SpotA : SpotB, Dark, q, 3, 3); }
        for (int pass = 0; pass < 2; pass++) foreach (var p in MapData.All)
        {
            bool top = p.Cat is "关键道具" or "钥匙" or "宝箱"; if (p.Rep != p || p.Absent || top != (pass == 1) || S.Hidden.Contains(p.Cat) || Region == null || !Region.Contains(p.LX, p.LZ)) continue; var q = ToScreen(p.LX, p.LZ); if (!Inside(q, r)) continue;
            bool taken = IsTaken(p, out var left); if (taken && S.Collected == CollectedMode.Hide) continue; if (taken && S.Collected == CollectedMode.Keep) taken = false;
            if (!_icon.TryGetValue(p.Cat, out var ic)) { var st = MapData.Styles[p.Cat]; ic = _icon[p.Cat] = (F(new SolidColorBrush(st.Color)), F(new SolidColorBrush(Color.FromArgb(150, 90, 92, 96))), Text(st.Glyph, S.IconSize * 0.62, Brushes.Black)); }
            double k = top ? r * 1.25 : r; dc.DrawEllipse(taken ? ic.dim : ic.fill, Dark, q, k, k); if (p.Variant != 0 && !p.Here) dc.DrawEllipse(null, Dash, q, k + 1, k + 1); if (p == Hover) dc.DrawEllipse(null, Sel, q, k + 3, k + 3);
            if (!taken && DoorOf(p) is { Key: not 0 } dk && Gate.Items?.GetValueOrDefault(dk.Key) > 0) dc.DrawEllipse(null, Can, q, k + 2, k + 2); // 有钥匙，可以去开
            if (S.IconSize >= 11) { if (taken && S.ShowTimer && left > 0) { var t = Text($"{Math.Ceiling(left)}", S.IconSize * 0.55, Brushes.White); dc.DrawText(t, new(q.X - t.Width / 2, q.Y - t.Height / 2)); } else dc.DrawText(ic.text, new(q.X - ic.text.Width / 2, q.Y - ic.text.Height / 2)); }
            if (Offers.Count > 0 && p.Npc && p.Members.Exists(m => Offers.Contains(m.Guid))) { var bp = new Point(q.X + k * 1.05, q.Y - k * 1.05); double br = Math.Max(4.5, k * .45); dc.DrawEllipse(NewFill, Dark, bp, br, br); var bt = Text("!", br * 1.7, Brushes.Black); dc.DrawText(bt, new(bp.X - bt.Width / 2, bp.Y - bt.Height / 2)); } // 有还没接的悬赏
            if (S.ShowHeight && HasPlayer && Math.Abs(p.LY - PY) > 4) { double sg = p.LY > PY ? -1 : 1; var a = new Point(q.X + k, q.Y + sg * k * 0.9); var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(a.X, a.Y + sg * 4), true, true); c.LineTo(new(a.X - 3.5, a.Y - sg * 1), true, false); c.LineTo(new(a.X + 3.5, a.Y - sg * 1), true, false); } dc.DrawGeometry(Brushes.White, Dark, g); }
        }
        if (Hover is { } hv)
        {   // 钥匙和门互相连线
            var ends = new List<Point>(); if (KeyOf(hv) is { } hk) { foreach (var d in hk.Doors) if (Here(d.X, d.Z)) ends.Add(ToScreen(d.X, d.Z)); } else if (DoorOf(hv) is { } hd && KeyPt(hd.Key) is { } kp && Here(kp.X, kp.Z)) ends.Add(ToScreen(kp.X, kp.Z));
            foreach (var q in ends) { dc.DrawLine(LinkPen, ToScreen(hv.LX, hv.LZ), q); if (Inside(q, r)) dc.DrawEllipse(null, Sel, q, r + 3, r + 3); else Arrow(dc, q, KeyFill); }
        }
        if (S.ShowQuests) DrawQuests(dc, r);
        if (HasPlayer)
        {
            var q = ToScreen(PX, PZ); dc.PushTransform(new RotateTransform((Yaw + Rot) * 180 / Math.PI, q.X, q.Y)); var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(q.X, q.Y - 10), true, true); c.PolyLineTo(new[] { new Point(q.X + 7, q.Y + 8), new Point(q.X, q.Y + 4), new Point(q.X - 7, q.Y + 8) }, true, false); }
            dc.DrawGeometry(Me, Dark, g); dc.Pop();
        }
        if (Note.Length > 0) { var t = Text(Note, 12, Brushes.White); t.MaxTextWidth = w * 0.7; t.TextAlignment = TextAlignment.Center; double y = h * 0.82; dc.DrawRoundedRectangle(Tip, null, new Rect(w * 0.15 - 4, y - 3, w * 0.7 + 8, t.Height + 6), 4, 4); dc.DrawText(t, new(w * 0.15, y)); }
        dc.Pop(); dc.DrawGeometry(null, Rim, clip);
        string tip = "";
        if (Hover is { } o)
        {
            string s = o.Kind == o.Cat ? o.Cat : $"{o.Cat} · {o.Kind}"; if (o.Random) s += o.Opened ? (o.Cat == "宝箱" ? "\n已打开" : "\n已拿走") : (o.Cat == "宝箱" ? "\n已刷新，还没打开" : "\n已刷新，还没拿"); if (o.Tier > 0) s += $"  T{o.Tier}"; if (Offers.Count > 0 && o.Members.Exists(m => Offers.Contains(m.Guid))) s += "\n有可以接的悬赏"; if (o.Npc) s += o.Here ? "\n实时位置" : "\n大概位置"; else if (o.Variant != 0 && !o.Here) s += o.Variant == 2 ? "\n任务期间出现" : "\n不一定出现"; if (o.Once && o.Cat != "上锁的门") s += "\n不再刷新"; if (KeyInfoText(o) is { Length: > 0 } kt) s += kt; if (KeyNow(o) != Gates.KeyState.Unknown) { } else if (IsTaken(o, out var l)) s += l > 0 ? $"\n已采集，约 {Math.Ceiling(l)} 分钟后恢复" : o.Cat == "上锁的门" ? "\n已打开" : "\n已采集，或当前没有出现"; if (o.Takeable && Unlocked) s += o.Cat == "上锁的门" ? "\n点击切换已打开" : "\n点击切换已采集";
            tip = s;
        }
        if (tip != TipText) { TipText = tip; TipChanged?.Invoke(); }
    }
    /// <summary>当前图标的说明，由单独的窗口显示在小地图旁边，不挡地图。</summary>
    public string TipText = ""; public event Action? TipChanged;
    /// <summary>悬停提示：钥匙写它的情况和能开的门，门写钥匙在哪。</summary>
    string KeyInfoText(Pt p)
    {
        if (KeyOf(p) is { } k) { var st = Gates.Say(KeyNow(p)); return (st == "" ? "" : "\n" + st) + string.Concat(k.Doors.Select(d => $"\n能开的门：{Where(p.X, p.Z, d.X, d.Y, d.Z)}" + (Gates.IsOpen(d, Gate) is { } o ? o ? "，已打开" : "，还没开" : ""))); }
        if (p.Cat == "钥匙") return "\n不是开门用的"; if (DoorOf(p) is not { } g) return ""; if (g.Key == 0) return "\n没有对应的钥匙"; if (KeyPt(g.Key) is not { } kp) return "\n钥匙没有固定的拾取点" + (Gate.Items?.GetValueOrDefault(g.Key) > 0 ? "\n钥匙在背包里" : "");
        var ks = Gates.IsOpen(g, Gate) == true ? "" : Gate.Items == null ? "" : Gate.Items.GetValueOrDefault(g.Key) > 0 ? "，在背包里" : KeyNow(kp) is Gates.KeyState.There or Gates.KeyState.NotYet ? "，" + Gates.Say(KeyNow(kp)) : "，不在背包里"; return $"\n钥匙位置：{Where(p.X, p.Z, kp.X, kp.Y, kp.Z)}{ks}";
    }
    static string Where(double x, double z, double tx, double ty, double tz)
    {
        var r = MapData.Regions.FindAll(a => a.Contains(tx, tz)).MinBy(a => (a.X1 - a.X0) * (a.Z1 - a.Z0)); if (r == null || !r.Contains(x, z)) return r == null ? "其他区域" : SettingsWindow.Zh(r.Name); double dx = tx - x, dz = tz - z; string[] n = { "北", "东北", "东", "东南", "南", "西南", "西", "西北" };
        return $"{n[((int)Math.Round(Math.Atan2(dx, dz) / (Math.PI / 4)) + 8) % 8]} {Math.Sqrt(dx * dx + dz * dz):0} 米";
    }
    static readonly Pen ArrowEdge = new(Brushes.White, 4) { LineJoin = PenLineJoin.Round };
    void Arrow(DrawingContext dc, Point e, Brush b, double m = 1)
    {
        double w = ActualWidth, h = ActualHeight; var c = new Point(w / 2, h / 2); var v = e - c; double k = S.Shape == MapShape.Circle ? (w / 2 - 2 - 11 * m) / v.Length : Math.Min((w / 2 - 2 - 11 * m) / Math.Max(1e-6, Math.Abs(v.X)), (h / 2 - 2 - 11 * m) / Math.Max(1e-6, Math.Abs(v.Y))); var p = c + v * k;
        dc.PushTransform(new RotateTransform(Math.Atan2(v.X, -v.Y) * 180 / Math.PI, p.X, p.Y)); var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new(p.X, p.Y - 9 * m), true, true); o.PolyLineTo(new[] { new Point(p.X + 8 * m, p.Y + 6 * m), new Point(p.X, p.Y + 2 * m), new Point(p.X - 8 * m, p.Y + 6 * m) }, true, false); } if (m > 1) dc.DrawGeometry(null, ArrowEdge, g); dc.DrawGeometry(b, Dark, g); dc.Pop();
    }
    static readonly Brush KeyFill = F(new SolidColorBrush(Color.FromRgb(255, 79, 163))); static readonly Pen LinkPen = F(new Pen(KeyFill, 1.8) { DashStyle = new DashStyle(new double[] { 3, 2 }, 0) }), Can = F(new Pen(new SolidColorBrush(Color.FromRgb(110, 235, 120)), 2.2));
    static readonly Color QuestColor = Color.FromRgb(90, 205, 255); static readonly Brush QuestFill = F(new SolidColorBrush(QuestColor)), TurnFill = F(new SolidColorBrush(Color.FromRgb(120, 235, 130))), LockFill = F(new SolidColorBrush(Color.FromRgb(225, 60, 50))), NewFill = F(new SolidColorBrush(Color.FromRgb(255, 214, 70)));
    static Pen Line(Color c, double w, bool dash) { var p = new Pen(new SolidColorBrush(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; if (dash) { p.DashStyle = new DashStyle(new[] { 1.2, 1.8 }, 0); p.DashCap = PenLineCap.Round; } return F(p); }
    static readonly Pen RouteBack = Line(Color.FromArgb(170, 8, 20, 30), 5.5, false), RoutePen = Line(QuestColor, 3, false), RouteDash = Line(QuestColor, 3, true);
    static readonly Brush StepFill = new SolidColorBrush(Color.FromRgb(20, 90, 150)); static readonly Pen RouteBack2 = new(StepFill, 1.2);
    /// <summary>点（控件内坐标）是否在地图上，圆形地图不含四角。</summary>
    public bool Covers(Point p) => Inside(p, 0);
    bool Here(double x, double z) => Region != null && Region.Contains(x, z);
    void DrawQuests(DrawingContext dc, double r)
    {
        if (Region == null || Quests.Count == 0) return; double w = ActualWidth, h = ActualHeight; r = Math.Max(r, 8); var rt = Route != null && Quests.Exists(t => t.Key == Route.Target.Key) ? Route : null;
        // 路线：实线步行，虚线要跳下、攀爬或爬梯子；传送处断开
        if (S.ShowRoute && rt?.Legs is { } legs)
        {
            StreamGeometry solid = new(), dash = new(); using (var a = solid.Open()) using (var b = dash.Open()) { Point last = default; bool cont = false; foreach (var l in legs) { bool walk = l.Kind <= PathGraph.Kind.Step; if (l.Kind == PathGraph.Kind.Teleport || !Here(l.A.X, l.A.Z) || !Here(l.B.X, l.B.Z)) { cont = false; continue; } var p = ToScreen(l.A.X, l.A.Z); var q = ToScreen(l.B.X, l.B.Z); if (!walk) { b.BeginFigure(p, false, false); b.LineTo(q, true, true); cont = false; continue; } if (!cont || p != last) a.BeginFigure(p, false, false); a.LineTo(q, true, true); last = q; cont = true; } }
            dc.DrawGeometry(null, RouteBack, solid); dc.DrawGeometry(null, RouteBack, dash); dc.DrawGeometry(null, RoutePen, solid); dc.DrawGeometry(null, RouteDash, dash);
            // 要跳下或爬上的地方画小箭头：朝下是跳下，朝上是攀爬或爬梯子
            foreach (var l in legs) if (l.Kind is PathGraph.Kind.Drop or PathGraph.Kind.Climb or PathGraph.Kind.Ladder && Math.Abs(l.B.Y - l.A.Y) > 1 && Here(l.A.X, l.A.Z) && ToScreen(l.A.X, l.A.Z) is var c && Inside(c, 7))
            {
                double k = l.B.Y > l.A.Y ? -1 : 1; var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new(c.X - 3.4, c.Y - 1.8 * k), true, true); o.LineTo(new(c.X + 3.4, c.Y - 1.8 * k), false, false); o.LineTo(new(c.X, c.Y + 3 * k), false, false); } dc.DrawEllipse(Brushes.White, RouteBack2, c, 6, 6); dc.DrawGeometry(StepFill, null, g);
            }
        }
        if (S.ShowRoute && rt != null) foreach (var b in rt.Blocks) if (Here(b.X, b.Z) && ToScreen(b.X, b.Z) is var q && Inside(q, 9)) { dc.DrawEllipse(LockFill, Sel, q, 8, 8); dc.DrawRectangle(Brushes.White, null, new Rect(q.X - 5, q.Y - 1.5, 10, 3)); }
        foreach (var t in Quests) if (Here(t.X, t.Z) && ToScreen(t.X, t.Z) is var q && Inside(q, r)) Mark(dc, q, t, r, t.Key == rt?.Target.Key);
        if (rt == null || !HasPlayer) return;
        // 路上缺钥匙时，指出钥匙的位置
        var need = rt.Blocks.Select(b => KeyPt(b.Key)).FirstOrDefault(p => p != null && (Gate.Items == null || KeyNow(p) == Gates.KeyState.There)); if (need != null && Here(need.X, need.Z)) { var kq = ToScreen(need.X, need.Z); if (Inside(kq, -r)) dc.DrawEllipse(null, Sel, kq, r * 1.25 + 4, r * 1.25 + 4); else Arrow(dc, kq, KeyFill); }
        // 下一个要去的地方：目标在别的区域时先指向传送入口
        double gx = rt.Target.X, gz = rt.Target.Z; bool away = false; if (rt.Legs != null) { foreach (var l in rt.Legs) if (l.Kind == PathGraph.Kind.Teleport) { gx = l.A.X; gz = l.A.Z; away = true; break; } } else if (!Here(gx, gz)) { Pill(dc, (rt.Target.Title == "" ? "" : rt.Target.Title + "\n") + $"在其他区域：{Where(PX, PZ, gx, rt.Target.Y, gz)}"); return; }
        if (!Here(gx, gz)) return; var e = ToScreen(gx, gz); if (away && Inside(e, 0)) { dc.DrawEllipse(null, RouteBack, e, 7, 7); dc.DrawEllipse(null, RoutePen, e, 7, 7); }
        if (!Inside(e, -r)) Arrow(dc, e, Fill(rt.Target), 1.8);
        Pill(dc, (rt.Target.Title == "" ? "" : rt.Target.Title + "\n") + (rt.Legs == null ? "直线 " : "") + $"{rt.Length:0} 米" + (Math.Abs(rt.Target.Y - PY) > 4 ? rt.Target.Y > PY ? $"，高 {rt.Target.Y - PY:0} 米" : $"，低 {PY - rt.Target.Y:0} 米" : "") + (away ? "（经传送口）" : "") + (rt.Target.Exact ? "" : " 大概位置") + (rt.Blocks.Count > 0 ? $"\n路上有障碍：{rt.Blocks[0].Why}" : "") + (need == null ? "" : $"\n钥匙位置：{Where(PX, PZ, need.X, need.Y, need.Z)}"));
    }
    static Brush Fill(QuestTarget t) => t.Kind == QuestKind.TurnIn ? TurnFill : t.Kind == QuestKind.New ? NewFill : QuestFill;
    void Mark(DrawingContext dc, Point q, QuestTarget t, double r, bool on)
    {
        double k = r * (on ? 1.45 : 1.15); var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(q.X, q.Y - k), true, true); c.PolyLineTo(new[] { new Point(q.X + k, q.Y), new Point(q.X, q.Y + k), new Point(q.X - k, q.Y) }, true, false); }
        dc.DrawGeometry(Fill(t), Dark, g); if (on) dc.DrawGeometry(null, Sel, g); var x = Text(t.Kind == QuestKind.TurnIn ? "交" : t.Kind == QuestKind.New ? "接" : "!", k * .95, Brushes.Black); dc.DrawText(x, new(q.X - x.Width / 2, q.Y - x.Height / 2));
    }
    void Pill(DrawingContext dc, string s) { var t = Text(s, 12, Brushes.White); t.TextAlignment = TextAlignment.Center; double w = ActualWidth, y = ActualHeight * (S.Shape == MapShape.Circle ? .09 : .03) + 4; dc.DrawRoundedRectangle(Tip, null, new Rect(w / 2 - t.Width / 2 - 8, y - 2, t.Width + 16, t.Height + 4), 8, 8); dc.DrawText(t, new(w / 2, y)); }
    QuestTarget? PickQuest(Point m) { if (!S.ShowQuests) return null; QuestTarget? best = null; double bd = Math.Max(S.IconSize, 16) * .8; foreach (var t in Quests) if (Here(t.X, t.Z)) { double d = (ToScreen(t.X, t.Z) - m).Length; if (d < bd) { bd = d; best = t; } } return best; }
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    Pt? Pick(Point m)
    {
        Pt? best = null; double bd = S.IconSize * 0.75; if (Region == null) return null;
        foreach (var p in MapData.All) if (Shown(p) && Region.Contains(p.LX, p.LZ)) { double d = (ToScreen(p.LX, p.LZ) - m).Length; if (d < bd) { bd = d; best = p; } }
        return best;
    }
    public Pt? Peek(Point m) => Pick(m); Pt? _over; DateTime _since;
    /// <summary>锁定后鼠标直接穿过小地图，收不到鼠标消息，改由定时查询的位置来显示说明；停留片刻才显示，避免战斗中划过时闪出来。null 表示鼠标不在地图上。</summary>
    public void HoverAt(Point? m) { var h = m is { } p && Covers(p) ? Pick(p) : null; var now = DateTime.UtcNow; if (h != _over) { _over = h; _since = now; } if (h != null && now - _since < TimeSpan.FromMilliseconds(120)) h = null; if (h != Hover) { Hover = h; InvalidateVisual(); } }
    public void ZoomBy(double f) { S.Zoom = Math.Clamp(S.Zoom * f, 0.4, 16); Changed?.Invoke(); InvalidateVisual(); }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { ZoomBy(e.Delta > 0 ? 1.15 : 1 / 1.15); e.Handled = true; }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { _down = e.GetPosition(this); _dx = CX; _dz = CZ; _press = true; _drag = false; CaptureMouse(); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var m = e.GetPosition(this);
        if (_press) { var d = m - _down; if (d.Length > 4) _drag = true; if (_drag) { double c = Math.Cos(-Rot), s = Math.Sin(-Rot); if (Follow) { Follow = false; c = Math.Cos(-Rot); s = Math.Sin(-Rot); } CX = _dx - (d.X * c - d.Y * s) / S.Zoom; CZ = _dz + (d.X * s + d.Y * c) / S.Zoom; Hover = null; InvalidateVisual(); } return; }
        var h = Pick(m); if (h != Hover) { Hover = h; InvalidateVisual(); }
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture(); bool click = _press && !_drag; _press = false; if (!click) return;
        if (PickQuest(e.GetPosition(this)) is { } qt) { var id = qt.Quest == "" ? qt.Key : qt.Quest; S.QuestPick = S.QuestPick == id ? "" : id; Changed?.Invoke(); InvalidateVisual(); return; }
        if (Pick(e.GetPosition(this)) is { Takeable: true } p) { if (!S.Taken.Remove(p.Id)) S.Taken[p.Id] = DateTime.UtcNow; Changed?.Invoke(); Hover = null; InvalidateVisual(); }
    }
    protected override void OnMouseLeave(MouseEventArgs e) { if (Hover != null) { Hover = null; InvalidateVisual(); } }
}
