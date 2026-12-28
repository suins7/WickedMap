using System; using System.Linq; using System.Windows; using System.Windows.Controls; using System.Windows.Media;
namespace WickedMap;

public sealed class SettingsWindow : Window
{
    readonly OverlayWindow _o; Settings S => _o.S; readonly StackPanel _p = new() { Margin = new(18) };
    public SettingsWindow(OverlayWindow o)
    {
        _o = o; Title = "恶意不息小地图 设置"; Width = 470; Height = 720; Topmost = true; WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = new("Microsoft YaHei UI"); FontSize = 13; Content = new ScrollViewer { Content = _p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Head("连接游戏"); Check("读取我的位置（只读，仅离线单人）", S.ConnectGame, v => S.ConnectGame = v); _p.Children.Add(new TextBlock { Text = "测试功能。只读取游戏内存，不写入，也不改动游戏文件。", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        Head("外观"); Pick("形状", new[] { "圆形", "方形" }, (int)S.Shape, i => S.Shape = (MapShape)i);
        Slide("大小", 140, 900, S.Size, v => S.Size = v, v => $"{v:0}"); Slide("透明度", 0.15, 1, S.Opacity, v => S.Opacity = v, v => $"{v * 100:0}%"); Slide("缩放", 0.4, 16, S.Zoom, v => S.Zoom = v, v => $"{v:0.0}"); Slide("图标大小", 8, 32, S.IconSize, v => S.IconSize = v, v => $"{v:0}");
        Pick("方向", new[] { "固定朝北", "跟随角色" }, S.RotateWithPlayer ? 1 : 0, i => S.RotateWithPlayer = i == 1); Check("标出目标比你高还是低", S.ShowHeight, v => S.ShowHeight = v);
        Slide("地图旋转角度", -180, 180, S.Turn, v => S.Turn = Math.Round(v / 5) * 5, v => $"{Math.Round(v / 5) * 5:0}°");
        Head("采集或打开后的点"); Pick("显示方式", new[] { "消失", "变灰", "保持不变" }, (int)S.Collected, i => S.Collected = (CollectedMode)i); Check("自动识别已采集（需连接游戏）", S.AutoCollect, v => S.AutoCollect = v); Slide("预计恢复（分钟）", 1, 240, S.RespawnMinutes, v => S.RespawnMinutes = v, v => $"{v:0}"); Check("变灰时显示剩余分钟", S.ShowTimer, v => S.ShowTimer = v);
        var clear = new Button { Content = $"清空采集记录（{S.Taken.Count}）", HorizontalAlignment = HorizontalAlignment.Left, Padding = new(10, 3, 10, 3), Margin = new(0, 6, 0, 0) }; clear.Click += (_, _) => { if (MessageBox.Show(this, "清空后所有点会重新显示，无法撤销。确定清空？", "清空采集记录", MessageBoxButton.OKCancel) == MessageBoxResult.OK) { S.Taken.Clear(); clear.Content = "清空采集记录（0）"; Done(); } }; _p.Children.Add(clear);
        Head("显示哪些点");
        Check("用小圆点标出宝箱和发光物品可能刷新的位置", S.ShowLootSpots, v => S.ShowLootSpots = v);
        foreach (var g in MapData.Styles.GroupBy(k => k.Value.Group))
        {
            _p.Children.Add(new TextBlock { Text = g.Key, Opacity = 0.7, Margin = new(0, 6, 0, 2) }); var w = new WrapPanel(); _p.Children.Add(w);
            foreach (var (cat, st) in g) { int n = MapData.Points.Count(p => p.Cat == cat); var c = new CheckBox { IsChecked = !S.Hidden.Contains(cat), Margin = new(0, 3, 14, 3), MinWidth = 118, Content = new TextBlock { Inlines = { new System.Windows.Documents.Run("● ") { Foreground = new SolidColorBrush(st.Color) }, new System.Windows.Documents.Run($"{cat}{(cat is "宝箱" or "发光物品" ? "" : $"（{n}）")}") } } }; void U() { if (c.IsChecked == true) S.Hidden.Remove(cat); else S.Hidden.Add(cat); Done(); } c.Checked += (_, _) => U(); c.Unchecked += (_, _) => U(); w.Children.Add(c); }
        }
        Head("查看其他区域"); var named = MapData.Regions.Where(r => r.Name != "").ToList(); var list = new ComboBox { ItemsSource = named.Select(r => Zh(r.Name)).ToList() }; list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0) _o.ShowRegion(named[list.SelectedIndex]); }; _p.Children.Add(list);
        Head("快捷键"); _p.Children.Add(new TextBlock { Text = "Ctrl+Alt+M  显示或隐藏\nCtrl+Alt+L  锁定或解锁（锁定后鼠标可穿透）\nCtrl+Alt+O  打开设置\nCtrl+Alt+加号 / 减号  缩放", LineHeight = 22 });
        if (_o.HotkeyProblem != "") _p.Children.Add(new TextBlock { Text = "以下快捷键被其他程序占用：" + _o.HotkeyProblem, Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap });
        _p.Children.Add(new TextBlock { Text = "虚线圈的点会随区域变化或任务出现，不一定每次都有。", Opacity = 0.7, Margin = new(0, 14, 0, 0), TextWrapping = TextWrapping.Wrap });
    }
    // 区域中文名是按游戏内部代号翻译的，可能和游戏里的叫法不同
    static readonly (string, string)[] Names = { ("sewerDungeon", "下水道"), ("shipPrologueInterior", "序章船舱"), ("shipPrologue", "序章船只"), ("marinWoodsTemple", "马林森林神殿"), ("mountainPassWolfDen", "山道狼穴"), ("hillsCave", "丘陵洞穴"), ("coastTowerCellar", "海岸塔地窖"), ("potionSellerCave", "药水商洞穴"), ("LaraAndReedHouse", "拉拉和里德的家"), ("outskirtsPlayerHousing", "郊外洞穴住所"), ("sacramentPlayerHousing", "城内玩家住宅"), ("sacramentTavern", "城内酒馆"), ("sacramentWarRoom", "城内作战室"), ("sacramentBeggarsAlley", "城内乞丐巷"), ("sacramentInteriorRookery", "城内贫民区住处"), ("infiniteDungeonMainEntrance", "地城入口"), ("infiniteDungeonCheckpoint", "地城检查点"), ("infiniteDungeonReward", "地城奖励房"), ("infiniteDungeonBoss", "地城 Boss 房"), ("infiniteDungeonArena", "地城竞技场") };
    static string Zh(string n) { foreach (var (k, v) in Names) if (n.StartsWith(k)) return n == k ? v : $"{v}（{n}）"; return n; }
    void Done() { _o.Apply(); _o.Dirty(); }
    void Head(string t) => _p.Children.Add(new TextBlock { Text = t, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new(0, _p.Children.Count == 0 ? 0 : 18, 0, 6) });
    void Row(string t, UIElement e) { var d = new DockPanel { Margin = new(0, 4, 0, 4) }; d.Children.Add(new TextBlock { Text = t, Width = 130, VerticalAlignment = VerticalAlignment.Center }); d.Children.Add(e); _p.Children.Add(d); }
    void Slide(string t, double a, double b, double v, Action<double> set, Func<double, string> f)
    {
        var d = new DockPanel(); var l = new TextBlock { Width = 48, Text = f(v), TextAlignment = TextAlignment.Right }; DockPanel.SetDock(l, Dock.Right); var s = new Slider { Minimum = a, Maximum = b, Value = v, IsMoveToPointEnabled = true }; s.ValueChanged += (_, e) => { set(e.NewValue); l.Text = f(e.NewValue); Done(); }; d.Children.Add(l); d.Children.Add(s); Row(t, d);
    }
    void Pick(string t, string[] o, int v, Action<int> set) { var s = new StackPanel { Orientation = Orientation.Horizontal }; for (int i = 0; i < o.Length; i++) { int k = i; var r = new RadioButton { Content = o[i], GroupName = t, IsChecked = i == v, Margin = new(0, 0, 16, 0) }; r.Checked += (_, _) => { set(k); Done(); }; s.Children.Add(r); } Row(t, s); }
    void Check(string t, bool v, Action<bool> set) { var c = new CheckBox { Content = t, IsChecked = v, Margin = new(0, 5, 0, 3) }; c.Checked += (_, _) => { set(true); Done(); }; c.Unchecked += (_, _) => { set(false); Done(); }; _p.Children.Add(c); }
}
