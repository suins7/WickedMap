using System; using System.Collections.Generic; using System.Linq; using System.Runtime.InteropServices; using System.Windows; using System.Windows.Controls; using System.Windows.Input; using System.Windows.Interop; using System.Windows.Media; using System.Windows.Threading;
namespace WickedMap;

/// <summary>小地图边上的任务图标，点开后选择要指引的任务。</summary>
public sealed class QuestPanel : Window
{
    [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v); [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f); [DllImport("user32")] static extern bool GetMonitorInfo(IntPtr h, ref MI m);
    struct RC { public int L, T, R, B; } struct MI { public int Size; public RC Mon, Work; public uint Flags; }
    static Brush C(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    static readonly Brush Back = C(238, 28, 31, 36), Edge = C(255, 200, 178, 130), RowOn = C(255, 38, 84, 108), RowOver = C(255, 52, 57, 66), Soft = C(255, 178, 184, 192), Gold = C(255, 255, 214, 70), Blue = C(255, 90, 205, 255);
    readonly OverlayWindow _o; readonly StackPanel _root = new() { Orientation = Orientation.Horizontal }, _rows = new() { Margin = new(6) }; readonly Border _icon, _list; readonly TextBlock _count; readonly Dictionary<string, TextBlock> _info = new(); string _sig = "?"; bool _left, _up;
    public IntPtr Handle { get; private set; } public bool IsOpen => _list.Visibility == Visibility.Visible;

    public QuestPanel(OverlayWindow o)
    {
        _o = o; Title = "恶意不息小地图 任务"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true; FontFamily = new("Microsoft YaHei UI"); FontSize = 13; Left = -9000;
        _count = new TextBlock { Text = "任务", Foreground = Gold, FontWeight = FontWeights.Bold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
        _icon = new Border { Width = 40, Height = 40, CornerRadius = new(20), Background = Back, BorderBrush = Edge, BorderThickness = new(1.5), Child = _count, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Top }; _icon.MouseLeftButtonDown += (_, e) => { Toggle(!IsOpen); e.Handled = true; };
        _list = new Border { Width = 250, CornerRadius = new(8), Background = Back, BorderBrush = Edge, BorderThickness = new(1), Margin = new(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, Child = new ScrollViewer { Content = _rows, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        _root.Children.Add(_icon); _root.Children.Add(_list); Content = _root; SizeChanged += (_, _) => Place(); SourceInitialized += (_, _) => { Handle = new WindowInteropHelper(this).Handle; SetWindowLong(Handle, -20, GetWindowLong(Handle, -20) | 0x80 | 0x08000000); };
    }
    /// <summary>窗口所在显示器的范围（界面单位）。</summary>
    public static Rect? Screen(Window w) { var h = new WindowInteropHelper(w).Handle; var m = new MI { Size = Marshal.SizeOf<MI>() }; if (h == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(h, 2), ref m)) return null; double k = VisualTreeHelper.GetDpi(w).DpiScaleX; return new Rect(m.Mon.L / k, m.Mon.T / k, (m.Mon.R - m.Mon.L) / k, (m.Mon.B - m.Mon.T) / k); }
    public void Toggle(bool open) { _sig = "?"; if (open) Fill(); _list.Visibility = open ? Visibility.Visible : Visibility.Collapsed; }
    /// <summary>贴在小地图靠屏幕中间的一侧，列表向屏幕内展开。</summary>
    public void Place()
    {
        if (_o.Handle == IntPtr.Zero || !_o.IsVisible) return; double k = VisualTreeHelper.GetDpi(_o).DpiScaleX; var m = new MI { Size = Marshal.SizeOf<MI>() }; if (!GetMonitorInfo(MonitorFromWindow(_o.Handle, 2), ref m)) return;
        double size = _o.S.Size, x = _o.Left, y = _o.Top + 32; bool left = x + size / 2 > (m.Mon.L + m.Mon.R) / 2.0 / k, up = y + size / 2 > (m.Mon.T + m.Mon.B) / 2.0 / k;
        if (left != _left) { _left = left; _root.Children.Clear(); foreach (var c in left ? new[] { _list, _icon } : new[] { _icon, _list }) _root.Children.Add(c); }
        if (up != _up) { _up = up; _icon.VerticalAlignment = _list.VerticalAlignment = up ? VerticalAlignment.Bottom : VerticalAlignment.Top; }
        Left = left ? x - ActualWidth - 4 : x + size + 4; Top = up ? y + size - ActualHeight : y;
    }
    /// <summary>鼠标是否在图标或展开的列表上（屏幕像素坐标）。</summary>
    public bool Hit(Point screen) { if (!IsVisible) return false; bool In(FrameworkElement e) { if (e.Visibility != Visibility.Visible || e.ActualWidth == 0) return false; var p = e.PointFromScreen(screen); return p.X >= 0 && p.Y >= 0 && p.X < e.ActualWidth && p.Y < e.ActualHeight; } return In(_icon) || In(_list); }
    /// <summary>任务或选择有变化时重建各行，否则只更新距离，避免点击时正好被换掉。</summary>
    public void Fill()
    {
        var q = _o.Quest; var s = _o.S; int n = q.Entries.Count(e => !e.New); var label = n > 0 ? $"任务\n{n}" : "任务"; if (_count.Text != label) _count.Text = label; _count.Foreground = s.QuestPick == QuestGuide.Off ? Soft : Gold; if (!IsOpen && _sig != "?") return;
        var sig = s.QuestPick + "|" + q.Ready + "|" + string.Join(",", q.Entries.Select(e => e.Id + e.New)); string auto = Auto(q);
        if (sig != _sig)
        {
            _sig = sig; _rows.Children.Clear(); _info.Clear(); _rows.Children.Add(new TextBlock { Text = "选择要指引的任务", Foreground = Soft, Margin = new(6, 2, 6, 5), FontSize = 12 });
            bool off = s.QuestPick == QuestGuide.Off, picked = off || q.Entries.Any(e => e.Id == s.QuestPick) || q.Targets.Any(t => t.Key == s.QuestPick); Row("", "自动选最近的", auto, !picked, Brushes.White); Row(QuestGuide.Off, "不指引任务", "不显示箭头和距离", off, Brushes.White);
            foreach (var e in q.Entries) Row(e.Id, e.New ? "可接：" + e.Title : e.Title, "", e.Id == s.QuestPick, e.New ? Gold : Blue);
            if (q.Entries.Count == 0) _rows.Children.Add(new TextBlock { Text = q.Ready ? "现在没有进行中的任务" : "进入离线单人存档后显示任务", Foreground = Soft, Margin = new(6, 4, 6, 4), TextWrapping = TextWrapping.Wrap });
        }
        if (_info.TryGetValue("", out var a)) a.Text = auto; foreach (var e in q.Entries) if (_info.TryGetValue(e.Id, out var t)) t.Text = Say(e, q);
    }
    string Auto(QuestGuide q) => q.Route is { } r && _o.S.QuestPick == "" ? $"现在指向：{(r.Target.Title == "" ? "可接的事" : r.Target.Title)}" : "";
    string Say(QuestEntry e, QuestGuide q)
    {
        if (e.Targets.Count == 0) return "游戏没有标出地点"; if (q.Route is { } r && r.Target.Quest == e.Id) return (r.Legs == null ? "直线 " : "路程 ") + $"{r.Length:0} 米" + (r.Blocks.Count > 0 ? "，路上有障碍" : "");
        var here = MapData.Find(_o.Map.PX, _o.Map.PY, _o.Map.PZ); var near = e.Targets.Where(t => here != null && here.Contains(t.X, t.Z)).Select(t => Math.Sqrt((t.X - _o.Map.PX) * (t.X - _o.Map.PX) + (t.Z - _o.Map.PZ) * (t.Z - _o.Map.PZ))).DefaultIfEmpty(-1).Min(); return near < 0 ? "在别的区域" : $"直线 {near:0} 米";
    }
    void Row(string id, string title, string info, bool on, Brush c)
    {
        var t = new TextBlock { Text = info, Foreground = Soft, FontSize = 11, TextWrapping = TextWrapping.Wrap }; _info[id] = t; var p = new StackPanel(); p.Children.Add(new TextBlock { Text = (on ? "● " : "") + title, Foreground = c, TextWrapping = TextWrapping.Wrap }); p.Children.Add(t);
        var b = new Border { Child = p, Padding = new(8, 4, 8, 5), Margin = new(0, 1, 0, 1), CornerRadius = new(5), Background = on ? RowOn : Brushes.Transparent, Cursor = Cursors.Hand }; b.MouseEnter += (_, _) => { if (!on) b.Background = RowOver; }; b.MouseLeave += (_, _) => { if (!on) b.Background = Brushes.Transparent; };
        b.MouseLeftButtonDown += (_, e) => { e.Handled = true; Choose(id); }; _rows.Children.Add(b);
    }
    public void Choose(string id) { _o.S.QuestPick = id; _o.Dirty(); Toggle(false); if (id == QuestGuide.Off) { _o.Map.Route = null; _o.Map.InvalidateVisual(); } Fill(); }
}

/// <summary>图标说明，显示在小地图外面的一侧；鼠标可以穿过，不接收操作。</summary>
public sealed class TipWindow : Window
{
    [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v);
    readonly OverlayWindow _o; readonly TextBlock _t = new() { Foreground = Brushes.White, FontSize = 13, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 }; /* 开发测试时可替换屏幕范围 */ public Func<Rect?> Area; public TipSide Used { get; private set; }
    public TipWindow(OverlayWindow o)
    {
        _o = o; Area = () => QuestPanel.Screen(_o); Title = "恶意不息小地图 说明"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true; FontFamily = new("Microsoft YaHei UI"); Left = -9000;
        Content = new Border { Child = _t, Padding = new(9, 5, 9, 6), CornerRadius = new(6), Background = new SolidColorBrush(Color.FromArgb(238, 28, 31, 36)), BorderBrush = new SolidColorBrush(Color.FromRgb(200, 178, 130)), BorderThickness = new(1) };
        SizeChanged += (_, _) => Place(); SourceInitialized += (_, _) => { var h = new WindowInteropHelper(this).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x20 | 0x08000000); };
    }
    /// <summary>按小地图当前悬停的图标显示、更新或隐藏。</summary>
    public void Sync() { var s = _o.IsVisible && _o.Map.Hover != null ? _o.Map.TipText : ""; if (s == "") { if (IsVisible) Hide(); return; } if (_t.Text != s) _t.Text = s; if (!IsVisible) { Show(); UpdateLayout(); } Place(); }
    public void Place()
    {
        if (!IsVisible || Area() is not { } a) return; double size = _o.S.Size, x = _o.Left, y = _o.Top + 32, w = ActualWidth, h = ActualHeight, bar = _o.Unlocked ? 32 : 0; var pn = _o.Panel; bool left = pn.IsVisible && pn.Left < x, right = pn.IsVisible && !left;
        Rect At(TipSide s) => s switch { TipSide.Top => new(x + (size - w) / 2, y - bar - h - 4, w, h), TipSide.Bottom => new(x + (size - w) / 2, y + size + 4, w, h), TipSide.Left => new((left ? pn.Left : x) - w - 4, y + (size - h) / 2, w, h), _ => new((right ? pn.Left + pn.ActualWidth : x + size) + 4, y + (size - h) / 2, w, h) };
        bool Fits(TipSide s) { var r = At(s); return s <= TipSide.Bottom ? r.Top >= a.Top && r.Bottom <= a.Bottom : r.Left >= a.Left && r.Right <= a.Right; }
        var want = _o.S.TipSide; var order = new[] { want, (TipSide)((int)want ^ 1), TipSide.Top, TipSide.Bottom, TipSide.Left, TipSide.Right }; Used = order.Where(Fits).DefaultIfEmpty(want).First(); var p = At(Used);
        Left = Math.Clamp(p.Left, a.Left, Math.Max(a.Left, a.Right - w)); Top = Math.Clamp(p.Top, a.Top, Math.Max(a.Top, a.Bottom - h));
    }
}

/// <summary>
/// 让小地图上的鼠标操作不传进游戏。游戏只在自己是前台窗口时接收鼠标，所以鼠标移到小地图上时先把焦点接过来，移开后还给游戏。
/// 不注入游戏，也不拦截系统输入。
/// </summary>
public sealed class FocusGuard
{
    [DllImport("user32")] static extern bool GetCursorPos(out PT p); [DllImport("user32")] static extern short GetAsyncKeyState(int k); [DllImport("user32")] static extern IntPtr GetForegroundWindow(); [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32")] static extern bool IsWindow(IntPtr h); [DllImport("user32")] static extern uint SendInput(uint n, ref INP i, int size);
    struct PT { public int X, Y; } struct INP { public uint Type, Pad; public int Dx, Dy; public uint Data, Flags, Time, Pad2; public nint Extra; }
    readonly OverlayWindow _o; readonly DispatcherTimer _t = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) }; IntPtr _game; DateTime _in, _out, _retry; bool _was;
    public Func<int, bool> IsGame = _ => false; /* 系统调用集中在这里，开发测试时可替换 */ public Func<(IntPtr, int)> Front = () => { var f = GetForegroundWindow(); GetWindowThreadProcessId(f, out int pid); return (f, pid); }; public Func<Point?> Cursor = () => GetCursorPos(out var c) ? new Point(c.X, c.Y) : null; public Func<bool> Held = AnyButton; public Func<IntPtr, bool> Raise = h => { var i = new INP(); SendInput(1, ref i, Marshal.SizeOf<INP>()); return SetForegroundWindow(h); }; /* 空的鼠标事件不移动也不点击，只为取得切换前台窗口的许可 */ public bool Took => _game != IntPtr.Zero;
    public FocusGuard(OverlayWindow o) { _o = o; _t.Tick += (_, _) => Tick(); }
    public void Start() => _t.Start(); public void Stop() { Return(); _t.Stop(); }
    static bool AnyButton() => new[] { 1, 2, 4, 5, 6 }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0);
    public void Tick()
    {
        var (f, pid) = Front(); if (f == IntPtr.Zero) return; bool mine = f == _o.Handle || f == _o.Panel.Handle; if (Took && !mine) _game = IntPtr.Zero; // 用户自己切到了别的窗口
        bool game = IsGame(pid); if (!game && !Took) { _was = false; return; } if (Cursor() is not { } p) return; bool panel = _o.Panel.Hit(p), map = !panel && _o.HitMap(p), on = panel || map; var now = DateTime.UtcNow;
        if (on && !_was) _in = now; if (!on && _was) _out = now; _was = on;
        // 锁定时只有任务图标能点；停留片刻才接管，避免战斗中鼠标划过时打断操作
        if (game && _o.S.GuardMouse && on && !Held() && now - _in >= TimeSpan.FromMilliseconds(map ? 0 : 60) && now >= _retry) { _retry = now.AddMilliseconds(150); if (Raise(panel ? _o.Panel.Handle : _o.Handle)) _game = f; }
        else if (Took && !on && !Held() && now - _out >= TimeSpan.FromMilliseconds(60)) Return();
    }
    /// <summary>把焦点还给游戏。</summary>
    public void Return() { var g = _game; _game = IntPtr.Zero; if (g != IntPtr.Zero && Valid(g)) Raise(g); } public Func<IntPtr, bool> Valid = IsWindow;
}
