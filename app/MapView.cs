using System; using System.Collections.Generic; using System.Globalization; using System.Windows; using System.Windows.Input; using System.Windows.Media;
namespace WickedMap;

/// <summary>地图画面：底图、点位、玩家箭头。坐标约定：世界 X 向右、Z 向上。</summary>
public sealed class MapView : FrameworkElement
{
    public Settings S = new(); public Region? Region; public double CX, CZ, PX, PY, PZ, Yaw; public bool HasPlayer, Follow = true, Unlocked; public string Note = "";
    public event Action? Changed; public Pt? Hover;
    static readonly Typeface Face = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    readonly Dictionary<string, (Brush fill, Brush dim, FormattedText text)> _icon = new(); double _iconSize; Point _down; double _dx, _dz; bool _drag, _press;
    static readonly Pen Dark = F(new Pen(new SolidColorBrush(Color.FromArgb(220, 15, 16, 18)), 1.2)), Dash = F(new Pen(Brushes.White, 1.2) { DashStyle = new DashStyle(new double[] { 2, 1.6 }, 0) }), Rim = F(new Pen(new SolidColorBrush(Color.FromArgb(230, 196, 172, 120)), 2)), Sel = F(new Pen(Brushes.White, 1.6));
    static readonly Brush Back = F(new SolidColorBrush(Color.FromRgb(20, 22, 25))), Tip = F(new SolidColorBrush(Color.FromArgb(225, 18, 20, 23))), SpotA = F(new SolidColorBrush(Color.FromArgb(150, 255, 176, 32))), SpotB = F(new SolidColorBrush(Color.FromArgb(150, 255, 227, 110))), Me = F(new SolidColorBrush(Color.FromRgb(255, 246, 214)));
    static T F<T>(T f) where T : Freezable { f.Freeze(); return f; }
    double Rot => S.RotateWithPlayer && HasPlayer && Follow ? -Yaw : S.Turn * Math.PI / 180;
    /// <summary>已加载区域里由游戏直接确认的状态：true 为已采集或当前不存在。</summary>
    public Dictionary<string, bool> LiveGone = new();

    public bool IsTaken(Pt p, out double left)
    {
        left = 0; if (p.Random) return p.Opened; if (!p.Takeable) return false; if (LiveGone.TryGetValue(p.Id, out var gone)) return gone; if (!S.Taken.TryGetValue(p.Id, out var t)) return false; if (p.Once || p.Cat == "关键道具") return true;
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
            bool top = p.Cat is "关键道具" or "宝箱"; if (p.Rep != p || p.Absent || top != (pass == 1) || S.Hidden.Contains(p.Cat) || Region == null || !Region.Contains(p.LX, p.LZ)) continue; var q = ToScreen(p.LX, p.LZ); if (!Inside(q, r)) continue;
            bool taken = IsTaken(p, out var left); if (taken && S.Collected == CollectedMode.Hide) continue; if (taken && S.Collected == CollectedMode.Keep) taken = false;
            if (!_icon.TryGetValue(p.Cat, out var ic)) { var st = MapData.Styles[p.Cat]; ic = _icon[p.Cat] = (F(new SolidColorBrush(st.Color)), F(new SolidColorBrush(Color.FromArgb(150, 90, 92, 96))), Text(st.Glyph, S.IconSize * 0.62, Brushes.Black)); }
            double k = top ? r * 1.25 : r; dc.DrawEllipse(taken ? ic.dim : ic.fill, Dark, q, k, k); if (p.Variant != 0 && !p.Here) dc.DrawEllipse(null, Dash, q, k + 1, k + 1); if (p == Hover) dc.DrawEllipse(null, Sel, q, k + 3, k + 3);
            if (S.IconSize >= 11) { if (taken && S.ShowTimer && left > 0) { var t = Text($"{Math.Ceiling(left)}", S.IconSize * 0.55, Brushes.White); dc.DrawText(t, new(q.X - t.Width / 2, q.Y - t.Height / 2)); } else dc.DrawText(ic.text, new(q.X - ic.text.Width / 2, q.Y - ic.text.Height / 2)); }
            if (S.ShowHeight && HasPlayer && Math.Abs(p.LY - PY) > 4) { double sg = p.LY > PY ? -1 : 1; var a = new Point(q.X + k, q.Y + sg * k * 0.9); var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(a.X, a.Y + sg * 4), true, true); c.LineTo(new(a.X - 3.5, a.Y - sg * 1), true, false); c.LineTo(new(a.X + 3.5, a.Y - sg * 1), true, false); } dc.DrawGeometry(Brushes.White, Dark, g); }
        }
        if (HasPlayer)
        {
            var q = ToScreen(PX, PZ); dc.PushTransform(new RotateTransform((Yaw + Rot) * 180 / Math.PI, q.X, q.Y)); var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(q.X, q.Y - 10), true, true); c.PolyLineTo(new[] { new Point(q.X + 7, q.Y + 8), new Point(q.X, q.Y + 4), new Point(q.X - 7, q.Y + 8) }, true, false); }
            dc.DrawGeometry(Me, Dark, g); dc.Pop();
        }
        if (Note.Length > 0) { var t = Text(Note, 12, Brushes.White); t.MaxTextWidth = w * 0.7; t.TextAlignment = TextAlignment.Center; double y = h * 0.82; dc.DrawRoundedRectangle(Tip, null, new Rect(w * 0.15 - 4, y - 3, w * 0.7 + 8, t.Height + 6), 4, 4); dc.DrawText(t, new(w * 0.15, y)); }
        dc.Pop(); dc.DrawGeometry(null, Rim, clip);
        if (Hover is { } o)
        {
            string s = o.Kind == o.Cat ? o.Cat : $"{o.Cat} · {o.Kind}"; if (o.Random) s += o.Opened ? (o.Cat == "宝箱" ? "\n已打开" : "\n已拿走") : (o.Cat == "宝箱" ? "\n已刷新，还没打开" : "\n已刷新，还没拿"); if (o.Tier > 0) s += $"  T{o.Tier}"; if (o.Cat == "商人") s += o.Here ? "\n实时位置" : "\n大概位置"; else if (o.Variant != 0 && !o.Here) s += o.Variant == 2 ? "\n任务期间出现" : "\n不一定出现"; if (o.Once && o.Cat != "上锁的门") s += "\n不再刷新"; if (IsTaken(o, out var l)) s += l > 0 ? $"\n已采集，约 {Math.Ceiling(l)} 分钟后恢复" : o.Cat == "上锁的门" ? "\n已打开" : "\n已采集，或当前没有出现"; if (o.Takeable) s += o.Cat == "上锁的门" ? "\n点击切换已打开" : "\n点击切换已采集";
            var t = Text(s, 12, Brushes.White); var q = ToScreen(o.LX, o.LZ); double x = Math.Clamp(q.X + 14, 2, Math.Max(2, w - t.Width - 14)), y = Math.Clamp(q.Y + 10, 2, Math.Max(2, h - t.Height - 10)); dc.DrawRoundedRectangle(Tip, Rim, new Rect(x, y, t.Width + 12, t.Height + 8), 4, 4); dc.DrawText(t, new(x + 6, y + 4));
        }
    }
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    Pt? Pick(Point m)
    {
        Pt? best = null; double bd = S.IconSize * 0.75; if (Region == null) return null;
        foreach (var p in MapData.All) if (Shown(p) && Region.Contains(p.LX, p.LZ)) { double d = (ToScreen(p.LX, p.LZ) - m).Length; if (d < bd) { bd = d; best = p; } }
        return best;
    }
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
        if (Pick(e.GetPosition(this)) is { Takeable: true } p) { if (!S.Taken.Remove(p.Id)) S.Taken[p.Id] = DateTime.UtcNow; Changed?.Invoke(); Hover = null; InvalidateVisual(); }
    }
    protected override void OnMouseLeave(MouseEventArgs e) { if (Hover != null) { Hover = null; InvalidateVisual(); } }
}
