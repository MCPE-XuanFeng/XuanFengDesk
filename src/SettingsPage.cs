using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace XuanFengDesk
{
    /// <summary>设置页：外观（主题/亚克力/强调色）、运行参数、实例高级配置、关于。</summary>
    public class SettingsPage : UserControl
    {
        readonly MainWindow _win;
        readonly StackPanel _host = new StackPanel();

        public SettingsPage(MainWindow win)
        {
            _win = win;
            var root = new Grid { Margin = new Thickness(18, 10, 18, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            var head = Ui.Text("设置", 15, Theme.TextPrimary, FontWeights.SemiBold);
            head.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(head, 0); root.Children.Add(head);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarDisabled() };
            scroll.Content = _host;
            Grid.SetRow(scroll, 1); root.Children.Add(scroll);
            Content = root;
        }

        static ScrollBarVisibility ScrollBarDisabled() { return ScrollBarVisibility.Disabled; }

        Border Section(string title, params UIElement[] rows)
        {
            var sp = new StackPanel();
            var t = Ui.Text(title, 12.5, Theme.TextPrimary, FontWeights.SemiBold);
            t.Margin = new Thickness(0, 0, 0, 6);
            sp.Children.Add(t);
            var body = new StackPanel();
            foreach (var r in rows) body.Children.Add(r);
            sp.Children.Add(body);
            var card = Ui.Card(sp, new Thickness(16, 14, 16, 14));
            card.Margin = new Thickness(0, 0, 0, 10);
            return card;
        }

        public void Reload()
        {
            _host.Children.Clear();
            var c = App.Conf;

            // 外观
            var darkSwitch = new FluentSwitch(c.Dark);
            darkSwitch.Toggled += v =>
            {
                c.Dark = v; Theme.IsDark = v; ConfigStore.Save(c);
                RebuildAll();
            };
            var acrylicSwitch = new FluentSwitch(c.Acrylic);
            acrylicSwitch.Toggled += v => { c.Acrylic = v; ConfigStore.Save(c); _win.Toast("亚克力效果将在下次启动生效"); };

            _host.Children.Add(Section("外观",
                Rows.Setting("深色主题", "Fluent 深色 / 浅色配色（立即生效）", darkSwitch),
                Rows.Setting("亚克力材质窗口", "调用 DWM Acrylic 模糊底（Windows 10 1803+）", acrylicSwitch),
                Rows.Setting("强调色", "Acrylic 之外的另一层品牌色，影响按钮与选中态", AccentRow())));

            // 运行参数
            var ansi = new FluentSwitch(c.AnsiConsole);
            ansi.Toggled += v => { c.AnsiConsole = v; ConfigStore.Save(c); };
            var autoScroll = new FluentSwitch(c.AutoScroll);
            autoScroll.Toggled += v => { c.AutoScroll = v; ConfigStore.Save(c); };
            var confirm = new FluentSwitch(c.ConfirmDestructive);
            confirm.Toggled += v => { c.ConfirmDestructive = v; ConfigStore.Save(c); };

            _host.Children.Add(Section("运行与显示",
                Rows.Setting("ANSI 彩色控制台", "启动 PocketMine 时附加 --enable-ansi 并在控制台解析颜色", ansi),
                Rows.Setting("自动滚动到最新行", "关闭后新日志不会拉动视图", autoScroll),
                Rows.Setting("危险操作二次确认", "删除实例/文件/插件前弹确认框", confirm)));

            // 实例高级
            if (App.Active != null)
            {
                var a = App.Active;
                _host.Children.Add(Section("当前实例：" + a.Name,
                    Rows.Setting("服务器类型", a.Kind == "nukkit" ? "Nukkit（Java）" : "PocketMine（PHP）", null),
                    Rows.Setting("目录", a.Dir, null),
                    PathRow("PHP 解释器", a.PhpPath, p => { a.PhpPath = p; ConfigStore.Save(c); }),
                    PathRow("Java 运行时", a.JavaPath, p => { a.JavaPath = p; ConfigStore.Save(c); }),
                    ArgRow("Java 参数", a.JavaArgs, v => { a.JavaArgs = v; ConfigStore.Save(c); }),
                    ArgRow("附加启动参数", a.LaunchArgs, v => { a.LaunchArgs = v; ConfigStore.Save(c); }),
                    Rows.Setting("崩溃自动重启", "进程非 0 退出时自动重开（最多 3 次）", AutoRestartSwitch(a))));

                // 定时备份
                var backupRows = new List<UIElement>();
                backupRows.Add(BackupIntervalRow(a));
                backupRows.Add(Rows.Setting("保留份数", "超出后自动删除最早的备份",
                    NumberBox(a.KeepBackups, 1, 200, v => { a.KeepBackups = v; ConfigStore.Save(c); })));
                var incWorld = new FluentSwitch(a.BackupIncludeWorlds);
                incWorld.Toggled += v => { a.BackupIncludeWorlds = v; ConfigStore.Save(c); };
                backupRows.Add(Rows.Setting("包含世界存档", "关闭则只备份配置与插件，体积更小", incWorld));

                var nextText = Ui.Text("下次备份：" + Scheduler.NextBackupText(a), 11.5, Theme.TextTertiary);
                nextText.Margin = new Thickness(0, 6, 0, 0);
                backupRows.Add(nextText);
                var nowBtn = new FluentButton("立即备份一次", Glyph.Shield, true) { HorizontalAlignment = HorizontalAlignment.Left, Height = 30, Margin = new Thickness(0, 10, 0, 0) };
                nowBtn.Click += (s, e) =>
                {
                    Scheduler.BackupNow(a);
                    _win.Toast("已开始后台备份");
                    Refresh();
                };
                backupRows.Add(nowBtn);
                backupRows.Add(KvLine("上次备份", string.IsNullOrEmpty(a.LastBackupAt) ? "从未" : a.LastBackupAt));

                _host.Children.Add(Section("定时备份", backupRows.ToArray()));
            }

            // 关于
            var info = new StackPanel();
            info.Children.Add(KvLine("程序", "玄风桌面版 XuanFeng Desk  v" + Theme.AppVersion));
            info.Children.Add(KvLine("界面", "WPF / .NET Framework 4.7 · Fluent Design 自绘控件"));
            info.Children.Add(KvLine("上游", "github.com/MCPE-XuanFeng/XuanFeng（Android · Material 3）"));
            info.Children.Add(KvLine("配置文件", ConfigStore.ConfigPath));
            var openCfg = new FluentButton("打开配置目录", Glyph.Folder, false, true) { HorizontalAlignment = HorizontalAlignment.Left, Height = 30, Margin = new Thickness(0, 10, 0, 0) };
            openCfg.Click += (s, e) => { try { Process.Start("explorer.exe", ConfigStore.AppDataDir); } catch { } };
            info.Children.Add(openCfg);
            _host.Children.Add(Section("关于", info));
        }

        UIElement KvLine(string k, string v)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(Ui.Text(k, 11.5, Theme.TextTertiary), 0);
            var kk = Ui.Text(k, 11.5, Theme.TextTertiary); Grid.SetColumn(kk, 0); g.Children.Add(kk);
            var vv = Ui.Text(v, 11.5, Theme.TextSecondary);
            vv.TextWrapping = TextWrapping.Wrap; vv.TextTrimming = TextTrimming.None;
            Grid.SetColumn(vv, 1); g.Children.Add(vv);
            return g;
        }

        UIElement AccentRow()
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var colors = new[] { "#4C8BF5", "#0D9488", "#7C5CC8", "#D9388B", "#E07A00", "#3FA34D" };
            foreach (var hex in colors)
            {
                var col = App.ParseColor(hex, Colors.CornflowerBlue);
                var dot = new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 8, 0),
                    Background = new SolidColorBrush(col), Cursor = System.Windows.Input.Cursors.Hand,
                    BorderThickness = new Thickness(2),
                    BorderBrush = App.Hex(Theme.Accent) == hex ? Brushes.White : Brushes.Transparent
                };
                var h = hex;
                dot.MouseLeftButtonUp += (s, e) =>
                {
                    App.Conf.Accent = h; Theme.Accent = App.ParseColor(h, Theme.Accent);
                    ConfigStore.Save(App.Conf);
                    RebuildAll();
                };
                sp.Children.Add(dot);
            }
            return sp;
        }

        FluentSwitch AutoRestartSwitch(InstanceConfig a)
        {
            var sw = new FluentSwitch(a.AutoRestart == 1);
            sw.Toggled += v => { a.AutoRestart = v ? 1 : 0; ConfigStore.Save(App.Conf); };
            return sw;
        }

        /// <summary>备份间隔：0（关）/1/3/6/12/24 小时。</summary>
        UIElement BackupIntervalRow(InstanceConfig a)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var choices = new List<KeyValuePair<string, int>> {
                new KeyValuePair<string,int>("关闭", 0),
                new KeyValuePair<string,int>("每 1 小时", 1),
                new KeyValuePair<string,int>("每 3 小时", 3),
                new KeyValuePair<string,int>("每 6 小时", 6),
                new KeyValuePair<string,int>("每 12 小时", 12),
                new KeyValuePair<string,int>("每 24 小时", 24)
            };
            int idx = choices.FindIndex(kv => kv.Value == a.AutoBackupHours);
            if (idx < 0) idx = 0;

            var box = new ComboBox
            {
                Width = 150, Height = 30, FontSize = 12,
                Background = Theme.ControlFill, Foreground = Theme.TextPrimary,
                BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center,
                FontFamily = Theme.FontFamily
            };
            foreach (var kv in choices) box.Items.Add(kv.Key);
            box.SelectedIndex = idx;
            box.SelectionChanged += (s, e) =>
            {
                int i = box.SelectedIndex;
                if (i < 0 || i >= choices.Count) return;
                a.AutoBackupHours = choices[i].Value;
                ConfigStore.Save(App.Conf);
                if (a.AutoBackupHours > 0) Scheduler.Start();
            };
            sp.Children.Add(box);
            return Rows.Setting("自动备份间隔", "后台定时打包，程序关闭期间不执行", sp);
        }

        /// <summary>紧凑的数字输入框（带范围钳制）。</summary>
        UIElement NumberBox(int value, int min, int max, Action<int> set)
        {
            var tb = new TextBox
            {
                Text = value.ToString(), Width = 70, Height = 28, FontSize = 12,
                FontFamily = Theme.MonoFont, TextAlignment = TextAlignment.Center,
                Foreground = Theme.TextPrimary, Background = Theme.ControlFill,
                BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            tb.LostFocus += (s, e) =>
            {
                int n;
                if (!int.TryParse(tb.Text, out n)) n = value;
                if (n < min) n = min;
                if (n > max) n = max;
                tb.Text = n.ToString();
                set(n);
            };
            return tb;
        }

        void Refresh() { Reload(); }

        UIElement PathRow(string label, string value, Action<string> set)
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            var tb = new TextBox
            {
                Text = value ?? "", Width = 340, Height = 28, FontSize = 11.5, FontFamily = Theme.MonoFont,
                Foreground = Theme.TextPrimary, Background = Theme.ControlFill, BorderBrush = Theme.Stroke,
                BorderThickness = new Thickness(1), Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            tb.TextChanged += (s, e) => set(tb.Text);
            bar.Children.Add(tb);
            var pick = new FluentButton("浏览", Glyph.Folder, false, true) { Height = 28, Margin = new Thickness(6, 0, 0, 0) };
            pick.Click += (s, e) =>
            {
                var f = PathPicker.PickFile("所有文件|*.exe;*.jar|可执行|*.exe|Java|java.exe", "选择运行时");
                if (f != null) { tb.Text = f; set(f); }
            };
            bar.Children.Add(pick);
            return Rows.Setting(label, null, bar);
        }

        UIElement ArgRow(string label, string value, Action<string> set)
        {
            var tb = new TextBox
            {
                Text = value ?? "", Width = 260, Height = 28, FontSize = 11.5, FontFamily = Theme.MonoFont,
                Foreground = Theme.TextPrimary, Background = Theme.ControlFill, BorderBrush = Theme.Stroke,
                BorderThickness = new Thickness(1), Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            tb.TextChanged += (s, e) => set(tb.Text);
            return Rows.Setting(label, null, tb);
        }

        void RebuildAll()
        {
            // 主题切换：就地刷新，不重建窗口（v1.1 会重建，导致页面/滚动/控制台内容全丢）
            try
            {
                ThemeSwitcher.Apply(_win, App.Conf.Dark);
                // 页面里的静态颜色也需要按新色板重绘：重建当前页实例
                _win.Navigate("settings");
            }
            catch
            {
                // 极端情况下回退到重建窗口，保证功能不丢
                var win = _win;
                var fresh = new MainWindow
                {
                    Left = win.Left, Top = win.Top, Width = win.Width, Height = win.Height,
                    WindowState = win.WindowState
                };
                App.Win = fresh;
                fresh.Show();
                win.Close();
                fresh.Navigate("settings");
            }
        }
    }
}
