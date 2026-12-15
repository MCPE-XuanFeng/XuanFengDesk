using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace XuanFengDesk
{
    /// <summary>
    /// 主窗口：Fluent 卡片式壳层 = 自绘标题栏 + 左侧 NavigationView + 内容区。
    /// 背景为 Mica 材质（Win10 1809 用 Acrylic 混合 + 渐变近似）。
    /// </summary>
    public partial class MainWindow : Window
    {
        // 骨架控件
        Grid _root;
        Border _titleBar;
        Border _navPane;
        ContentControl _host;
        TextBlock _navHeader;
        Border _statusPill;
        TextBlock _statusText;
        StackPanel _navItems;
        readonly Dictionary<string, FluentNavItem> _nav = new Dictionary<string, FluentNavItem>();
        string _current = "dashboard";

        // 页面实例
        DashboardPage _dashboard;
        ConsolePage _console;
        FilesPage _files;
        PluginsPage _plugins;
        BackupPage _backup;
        SettingsPage _settings;

        public MainWindow()
        {
            Title = "玄风桌面版 XuanFeng Desk";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Width = 1180; Height = 760;
            MinWidth = 940; MinHeight = 600;
            FontFamily = Theme.FontFamily;
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            UseLayoutRounding = true;

            BuildShell();
            App.InstanceChanged += () => { RefreshAll(); };
            App.ServerOutput += (id, line) => { };
            RefreshAll();
            Navigate("dashboard");
        }

        void BuildShell()
        {
            _root = new Grid();

            // 材质底
            var backdrop = new Border
            {
                Background = Theme.MicaBackground(),
                CornerRadius = new CornerRadius(12),
                BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Effect = Theme.Shadow(24, 0.28, 4)
            };
            _root.Children.Add(backdrop);

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });   // 标题栏
            layout.RowDefinitions.Add(new RowDefinition());                                 // 主体

            // ---------------- 标题栏 ----------------
            _titleBar = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(12, 12, 0, 0),
                Padding = new Thickness(0)
            };
            var tbGrid = new Grid();
            tbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tbGrid.ColumnDefinitions.Add(new ColumnDefinition());
            tbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var logo = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(6),
                Background = new LinearGradientBrush(Theme.Accent, Color.FromRgb(0x7C, 0x5C, 0xC8), 45),
                Child = Ui.Icon(Glyph.Globe, 12, Brushes.White)
            };
            brand.Children.Add(logo);
            var t1 = Ui.Text("玄风桌面版", 13, Theme.TextPrimary, FontWeights.SemiBold);
            t1.Margin = new Thickness(10, 0, 8, 0);
            brand.Children.Add(t1);
            brand.Children.Add(Ui.Text("Windows · Fluent Edition", 11, Theme.TextTertiary));
            Grid.SetColumn(brand, 0); tbGrid.Children.Add(brand);

            // 状态胶囊
            var statusWrap = new Border { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0), Padding = new Thickness(10, 4, 12, 4), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)) };
            _statusPill = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = Theme.TextTertiary, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(_statusPill);
            _statusText = Ui.Text("未启动", 11.5, Theme.TextSecondary);
            sp.Children.Add(_statusText);
            statusWrap.Child = sp;
            Grid.SetColumn(statusWrap, 1); statusWrap.HorizontalAlignment = HorizontalAlignment.Left; statusWrap.Margin = new Thickness(260, 0, 0, 0);
            tbGrid.Children.Add(statusWrap);

            // 窗口按钮
            var sys = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            sys.Children.Add(WindowBtn(Glyph.Minimize, () => WindowState = WindowState.Minimized));
            sys.Children.Add(WindowBtn(Glyph.Maximize, ToggleMax));
            var close = WindowBtn(Glyph.Close, () => { Close(); });
            close.MouseEnter += (s, e) => close.Background = new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C));
            close.MouseLeave += (s, e) => close.Background = Brushes.Transparent;
            sys.Children.Add(close);
            Grid.SetColumn(sys, 2); tbGrid.Children.Add(sys);

            _titleBar.Child = tbGrid;
            _titleBar.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } } };
            Grid.SetRow(_titleBar, 0);
            layout.Children.Add(_titleBar);

            // ---------------- 主体 ----------------
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
            body.ColumnDefinitions.Add(new ColumnDefinition());

            _navPane = new Border { Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), Padding = new Thickness(0, 6, 0, 10) };
            var navStack = new StackPanel();
            _navHeader = Ui.Text("通用", 11, Theme.TextTertiary, FontWeights.SemiBold);
            _navHeader.Margin = new Thickness(16, 8, 0, 6);
            navStack.Children.Add(_navHeader);

            _navItems = new StackPanel();
            AddNav(_navItems, "dashboard", Glyph.Home, "仪表盘");
            AddNav(_navItems, "console", Glyph.Console, "控制台");
            AddNav(_navItems, "files", Glyph.Folder, "文件管理");
            AddNav(_navItems, "plugins", Glyph.Plugin, "插件与配置");
            AddNav(_navItems, "backup", Glyph.Shield, "备份与还原");
            navStack.Children.Add(_navItems);

            var h2 = Ui.Text("系统", 11, Theme.TextTertiary, FontWeights.SemiBold);
            h2.Margin = new Thickness(16, 18, 0, 6);
            navStack.Children.Add(h2);
            var navItems2 = new StackPanel();
            AddNav(navItems2, "settings", Glyph.Settings, "设置");
            navStack.Children.Add(navItems2);

            // 底部版本信息
            var ver = Ui.Text("v" + Theme.AppVersion + " · .NET / WPF", 10.5, Theme.TextTertiary);
            ver.Margin = new Thickness(18, 0, 0, 0);
            ver.VerticalAlignment = VerticalAlignment.Bottom;
            var navRoot = new Grid();
            navRoot.Children.Add(navStack);
            navRoot.Children.Add(ver);
            _navPane.Child = navRoot;
            Grid.SetColumn(_navPane, 0);
            body.Children.Add(_navPane);

            // 内容宿主
            var hostWrap = new Border { Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)) };
            _host = new ContentControl();
            hostWrap.Child = _host;
            Grid.SetColumn(hostWrap, 1);
            body.Children.Add(hostWrap);

            Grid.SetRow(body, 1);
            layout.Children.Add(body);

            _root.Children.Add(layout);
            Content = _root;

            SourceInitialized += (s, e) =>
            {
                var helper = new System.Windows.Interop.WindowInteropHelper(this);
                // DWM 深色调（标题隐藏但影响圆角与边框）
                Native.UseDarkTitleBar(this, Theme.IsDark);
                if (App.Conf.Acrylic)
                    Native.EnableAcrylic(this, 0x00101010, Theme.IsDark ? (byte)0xB4 : (byte)0xD0);
            };
            StateChanged += (s, e) => { RootCorner(WindowState == WindowState.Maximized ? 0 : 12); };
        }

        void RootCorner(double r)
        {
            var b = _root.Children.Count > 0 ? _root.Children[0] as Border : null;
            if (b != null) b.CornerRadius = new CornerRadius(r);
        }

        /// <summary>
        /// 主题切换时刷新壳层自身的材质底与导航背板。
        /// 其余控件由 ThemeSwitcher 遍历可视树统一处理。
        /// </summary>
        public void RefreshBackdrop()
        {
            var b = _root.Children.Count > 0 ? _root.Children[0] as Border : null;
            if (b != null)
            {
                b.Background = Theme.MicaBackground();
                b.BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
            }
            if (_navPane != null)
                _navPane.Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
            if (_statusPill != null || _statusText != null) RefreshAll();
        }

        void ToggleMax()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        Border WindowBtn(string glyph, Action act)
        {
            var b = new Border { Width = 46, Height = 36, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var ic = Ui.Icon(glyph, 10, Theme.TextSecondary);
            b.Child = ic;
            b.MouseEnter += (s, e) => { b.Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)); ic.Foreground = Theme.TextPrimary; };
            b.MouseLeave += (s, e) => { b.Background = Brushes.Transparent; ic.Foreground = Theme.TextSecondary; };
            b.MouseLeftButtonUp += (s, e) => act();
            return b;
        }

        void AddNav(StackPanel parent, string key, string glyph, string label)
        {
            var item = new FluentNavItem(key, glyph, label);
            item.Clicked += Navigate;
            _nav[key] = item;
            parent.Children.Add(item);
        }

        public void Navigate(string key)
        {
            _current = key;
            foreach (var kv in _nav) kv.Value.Selected = kv.Key == key;
            switch (key)
            {
                case "dashboard":
                    if (_dashboard == null) _dashboard = new DashboardPage(this);
                    _dashboard.Reload();
                    _host.Content = _dashboard;
                    break;
                case "console":
                    if (_console == null) _console = new ConsolePage(this);
                    _host.Content = _console;
                    break;
                case "files":
                    if (_files == null) _files = new FilesPage(this);
                    _files.Reload();
                    _host.Content = _files;
                    break;
                case "plugins":
                    if (_plugins == null) _plugins = new PluginsPage(this);
                    _plugins.Reload();
                    _host.Content = _plugins;
                    break;
                case "backup":
                    if (_backup == null) _backup = new BackupPage(this);
                    _backup.Reload();
                    _host.Content = _backup;
                    break;
                case "settings":
                    if (_settings == null) _settings = new SettingsPage(this);
                    _settings.Reload();
                    _host.Content = _settings;
                    break;
            }
            FadeIn(_host);
        }

        void FadeIn(UIElement el)
        {
            el.Opacity = 0;
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        public void RefreshAll()
        {
            var inst = App.Active;
            int running = App.RunningCount;
            bool activeRunning = inst != null && App.IsRunning(inst.Id);
            _statusPill.Background = activeRunning ? Theme.Success : (running > 0 ? Theme.Warning : (inst == null ? Theme.TextTertiary : Theme.Warning));
            if (running > 0)
                _statusText.Text = running + " 个运行中" + (activeRunning ? " · 当前：" + inst.Name : "");
            else
                _statusText.Text = inst == null ? "未选择实例" : "已停止 · " + inst.Name;
            if (_dashboard != null) _dashboard.Reload();
            if (_console != null) _console.SyncInstance();
            Title = inst == null ? "玄风桌面版 XuanFeng Desk" : inst.Name + " — 玄风桌面版";
        }

        /// <summary>在状态胶囊位置临时显示一条提示（搜索命中数等）。</summary>
        public void ShowStatusHint(string text)
        {
            _statusText.Text = text;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            t.Tick += (s, e) => { t.Stop(); RefreshAll(); };
            t.Start();
        }

        public void Toast(string text, bool ok = true)
        {
            var b = new Border
            {
                Background = Theme.CardFill, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 16, 10),
                Child = Ui.Text(text, 12, ok ? Theme.TextPrimary : Theme.Danger),
                Effect = Theme.Shadow(16, 0.25, 3),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 24, 24), Opacity = 0
            };
            var layer = (Grid)_root;
            layer.Children.Add(b);
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150));
            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300)) { BeginTime = TimeSpan.FromMilliseconds(2200) };
            fadeOut.Completed += (s, e) => { try { layer.Children.Remove(b); } catch { } };
            b.BeginAnimation(OpacityProperty, fade);
            b.BeginAnimation(OpacityProperty, fadeOut);
        }
    }
}
