using System; using System.IO; using System.Linq; using System.Threading; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging;
namespace WickedMap;

public static class Program
{
    [STAThread]
    public static int Main(string[] a)
    {
        if (a.Length == 4 && a[0] == "--bake") { MapData.Bake(a[1], a[2], a[3]); return 0; }
        if (a.Length == 2 && a[0] == "--probe") { using var l = new GameLink(); File.WriteAllText(a[1], l.Trace() + l.Probe(20)); return 0; }
        if (a.Length == 2 && a[0] == "--linked") { using var l = new GameLink(); File.WriteAllText(a[1], l.DumpLinked()); File.WriteAllText(a[1] + ".clock", l.ClockTest()); return 0; }
        if (a.Length == 2 && a[0] == "--heading") { using var l = new GameLink(); var sb = new System.Text.StringBuilder(); double px = 0, pz = 0; for (int i = 0; i < 400; i++) { if (l.Read(false) is { } q) { double dx = q.X - px, dz = q.Z - pz; if (i % 40 == 0 || Math.Sqrt(dx * dx + dz * dz) is > 0.15 and < 3) sb.AppendLine($"{q.X:0.00} {q.Z:0.00} 朝向 {q.Yaw * 180 / Math.PI:0} 移动方向 {Math.Atan2(dx, dz) * 180 / Math.PI:0} 距离 {Math.Sqrt(dx * dx + dz * dz):0.00}"); px = q.X; pz = q.Z; } else sb.AppendLine(l.Status); Thread.Sleep(100); } File.WriteAllText(a[1], sb.ToString()); return 0; }
        MapData.Load(); if (a.Length == 2 && a[0] == "--shots") return Shots(a[1]);
        using var one = new Mutex(true, "WickedMap.Single", out bool first); if (!first) { MessageBox.Show("小地图已经在运行，请看右下角托盘图标。", "恶意不息小地图"); return 1; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var w = new OverlayWindow(Settings.Load(), !a.Contains("--no-game"));
        using var tray = new System.Windows.Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = "恶意不息小地图", Visible = true, ContextMenuStrip = new() };
        tray.ContextMenuStrip.Items.Add("设置", null, (_, _) => w.OpenSettings()); tray.ContextMenuStrip.Items.Add("显示或隐藏", null, (_, _) => w.ToggleVisible()); tray.ContextMenuStrip.Items.Add("锁定或解锁", null, (_, _) => w.SetUnlocked(!w.Unlocked)); tray.ContextMenuStrip.Items.Add("退出", null, (_, _) => { w.Close(); app.Shutdown(); });
        tray.DoubleClick += (_, _) => w.OpenSettings(); w.Show(); app.Run(); return 0;
    }
    /// <summary>离屏渲染几张画面用于检查，不显示窗口。</summary>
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
            File.WriteAllText(Path.Combine(dir, "live.txt"), "随机战利品 " + string.Join(" ", MapData.Spawned.Values.Select(p => $"{p.Kind}@{p.X},{p.Z}:{(p.Opened ? "已开" : "未开")}")) + "\n门 " + string.Join(" ", MapData.Points.Where(p => p.Cat == "上锁的门" && live.ContainsKey(p.Id)).Select(p => $"{p.X},{p.Z}:{(live[p.Id] ? "开" : "关")}")) + $"\n每次 {sw0.ElapsedMilliseconds / 10.0} ms，确认 {live.Count}，已无 {live.Values.Count(v => v)}，商人 {string.Join(" ", MapData.Points.Where(p => p.Cat == "商人" && p.Rep == p && (p.Here || p.Absent || p.Area == "sacramentA")).Select(p => $"{p.Raw}:{(p.Here ? "在场" : p.Absent ? "没有" : "大概")}@{p.LX:0},{p.LZ:0}"))}，记录 {st.Taken.Count}\n" + string.Join("\n", MapData.Points.Where(p => live.TryGetValue(p.Id, out var g) && g && p.Variant == 0).Select(p => $"{p.Cat} {p.Raw} {p.X} {p.Z}")));
            Shot("live", v => { v.S = st; v.LiveGone = live; v.HasPlayer = true; v.PX = v.CX = snap.X; v.PZ = v.CZ = snap.Z; v.PY = snap.Y; v.Yaw = snap.Yaw; v.Region = MapData.Find(snap.X, snap.Y, snap.Z); });
        }
        void Me(MapView v) { v.HasPlayer = true; v.PX = v.CX; v.PZ = v.CZ; v.PY = 45; v.Yaw = 0.8; }
        Shot("circle", Me); Shot("square-rotated", v => { v.S.Shape = MapShape.Square; v.S.RotateWithPlayer = true; v.CX = 90; v.CZ = -60; Me(v); }); Shot("overview", v => { v.S.Shape = MapShape.Square; v.S.Size = 900; v.S.Zoom = 1; v.S.IconSize = 8; v.CX = 230; v.CZ = 160; });
        Shot("dim-hover", v => { v.S.Collected = CollectedMode.Dim; v.CX = 90; v.CZ = -60; Me(v); foreach (var p in MapData.Points.Where(p => p.Takeable).Where((_, i) => i % 2 == 0)) v.S.Taken[p.Id] = DateTime.UtcNow.AddMinutes(-20); v.Hover = MapData.Points.Where(p => p.Takeable).OrderBy(p => Math.Abs(p.X - 95) + Math.Abs(p.Z + 65)).First(); });
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var ow = new OverlayWindow(new Settings { Left = 0, Top = 0 }, false) { Left = -9000 }; ow.Show(); var sw = new SettingsWindow(ow) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = 0, Height = 1150 }; sw.Show();
        foreach (var (n, win) in new (string, Window)[] { ("overlay", ow), ("settings", sw) }) { win.UpdateLayout(); win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); var fe = (FrameworkElement)win.Content; var b = new RenderTargetBitmap((int)fe.ActualWidth, (int)fe.ActualHeight, 96, 96, PixelFormats.Pbgra32); var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, fe.ActualWidth, fe.ActualHeight)); dc.DrawRectangle(new VisualBrush(fe), null, new Rect(0, 0, fe.ActualWidth, fe.ActualHeight)); } b.Render(dv); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var o = File.Create(Path.Combine(dir, n + ".png")); e.Save(o); }
        File.WriteAllText(Path.Combine(dir, "hotkeys.txt"), ow.HotkeyProblem); app.Shutdown(); return 0;
    }
}
