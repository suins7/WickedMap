using System; using System.Runtime.InteropServices; using System.Threading; using System.Threading.Tasks; using System.Windows; using System.Windows.Controls; using System.Windows.Input; using System.Windows.Interop; using System.Windows.Media; using System.Windows.Threading;
namespace WickedMap;

public sealed class OverlayWindow : Window
{
    [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk); [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h, int id);
    public readonly Settings S; public readonly MapView Map = new(); public readonly GameLink Link = new(); readonly Collector _col = new(); readonly Border _bar; readonly TextBlock _title; readonly CancellationTokenSource _stop = new();
    readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromSeconds(1.5) }; readonly bool _useGame; IntPtr _hwnd; SettingsWindow? _set; double _tx, _tz;
    public bool Unlocked { get; private set; } public string HotkeyProblem = "";
    static readonly (uint vk, string name)[] Keys = { (0x4D, "M"), (0x4C, "L"), (0x4F, "O"), (0xBB, "加号"), (0xBD, "减号") };

    public OverlayWindow(Settings s, bool useGame)
    {
        S = s; _useGame = useGame; Map.S = s; Title = "恶意不息小地图"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true;
        _title = new TextBlock { Text = "拖这里移动", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 8, 0) };
        Button B(string t, Action a) { var b = new Button { Content = t, Margin = new(2), Padding = new(7, 1, 7, 1) }; b.Click += (_, _) => a(); return b; }
        var dock = new DockPanel(); var btn = new StackPanel { Orientation = Orientation.Horizontal }; btn.Children.Add(B("居中", Recenter)); btn.Children.Add(B("设置", OpenSettings)); btn.Children.Add(B("锁定", () => SetUnlocked(false))); DockPanel.SetDock(btn, Dock.Right); dock.Children.Add(btn); dock.Children.Add(_title);
        _bar = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 32, 35, 40)), CornerRadius = new(6), Child = dock, Height = 28, Margin = new(0, 0, 0, 4), Cursor = Cursors.SizeAll }; _bar.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) { DragMove(); S.Left = Left; S.Top = Top; Dirty(); } };
        var root = new StackPanel(); root.Children.Add(_bar); root.Children.Add(Map); Content = root; _save.Tick += (_, _) => { _save.Stop(); S.Save(); }; Map.Changed += Dirty;
        Left = double.IsNaN(S.Left) ? SystemParameters.WorkArea.Right - S.Size - 30 : S.Left; Top = double.IsNaN(S.Top) ? SystemParameters.WorkArea.Top + 30 : S.Top;
        if (Left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60 || Left < SystemParameters.VirtualScreenLeft - 60 || Top > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60 || Top < SystemParameters.VirtualScreenTop - 60) { Left = 100; Top = 100; }
        Map.Region = MapData.Regions[0]; Map.CX = _tx = 260; Map.CZ = _tz = 250; Apply(); SetUnlocked(true);
    }
    public void Dirty() { _save.Stop(); _save.Start(); }
    public void Apply() { Map.Width = Map.Height = S.Size; Map.Opacity = S.Opacity; Map.InvalidateVisual(); }
    public void Recenter() { Map.Follow = true; if (Map.HasPlayer) { Map.CX = _tx; Map.CZ = _tz; } Map.InvalidateVisual(); }
    public void ShowRegion(Region r) { Map.Region = r; Map.Follow = false; Map.CX = (r.X0 + r.X1) / 2; Map.CZ = (r.Z0 + r.Z1) / 2; Map.InvalidateVisual(); }
    public void SetUnlocked(bool u)
    {
        Unlocked = Map.Unlocked = u; _bar.Visibility = u ? Visibility.Visible : Visibility.Hidden; if (!u) { Map.Hover = null; Recenter(); }
        if (_hwnd != IntPtr.Zero) { int ex = GetWindowLong(_hwnd, -20) | 0x80 | 0x08000000; SetWindowLong(_hwnd, -20, u ? ex & ~0x20 : ex | 0x20); }
    }
    public void OpenSettings() { if (_set == null) { _set = new SettingsWindow(this); _set.Closed += (_, _) => _set = null; _set.Show(); } _set.Activate(); }
    public void ToggleVisible() { if (IsVisible) Hide(); else Show(); }
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e); _hwnd = new WindowInteropHelper(this).Handle; HwndSource.FromHwnd(_hwnd)!.AddHook(Hook);
        for (int i = 0; i < Keys.Length; i++) if (!RegisterHotKey(_hwnd, i + 1, 0x0001 | 0x0002, Keys[i].vk)) HotkeyProblem += (HotkeyProblem == "" ? "" : "、") + "Ctrl+Alt+" + Keys[i].name;
        SetUnlocked(Unlocked); if (_useGame) _ = Task.Run(Loop);
    }
    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool done)
    {
        if (msg != 0x0312) return IntPtr.Zero; done = true;
        switch ((int)w) { case 1: ToggleVisible(); break; case 2: SetUnlocked(!Unlocked); break; case 3: OpenSettings(); break; case 4: Map.ZoomBy(1.25); break; case 5: Map.ZoomBy(0.8); break; }
        return IntPtr.Zero;
    }
    async Task Loop()
    {
        for (int i = 0; !_stop.IsCancellationRequested; i++)
        {
            bool on = S.ConnectGame; var s = on ? Link.Read(i % 10 == 0) : null; var note = on ? Link.Status : "";
            try { await Dispatcher.InvokeAsync(() => OnSnapshot(s, note)); await Task.Delay(s == null ? 1000 : 33, _stop.Token); } catch (OperationCanceledException) { return; }
        }
    }
    public void OnSnapshot(GameLink.Snapshot? s, string note)
    {
        Map.Note = s == null ? note : ""; if (s == null) { Map.HasPlayer = false; _col.Reset(); Map.LiveGone.Clear(); MapData.ClearLive(); MapData.Spawned.Clear(); Map.InvalidateVisual(); return; }
        Map.HasPlayer = true; Map.PX = _tx = s.X; Map.PY = s.Y; Map.PZ = _tz = s.Z; Map.Yaw = s.Yaw; var r = MapData.Find(s.X, s.Y, s.Z);
        if (Map.Follow) { Map.Region = r; Map.CX = _tx; Map.CZ = _tz; } if (r == null) Map.Note = "这个地点没有地图数据"; if (s.Full && _col.Update(S, s, Map.LiveGone)) Dirty(); Map.InvalidateVisual();
    }
    protected override void OnClosed(EventArgs e) { _stop.Cancel(); for (int i = 0; i < Keys.Length; i++) UnregisterHotKey(_hwnd, i + 1); S.Save(); base.OnClosed(e); }
}
