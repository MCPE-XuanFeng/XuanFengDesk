using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace XuanFengDesk
{
    /// <summary>仪表盘：实例列表 + 运行控制 + 环境诊断（Fluent 卡片布局）。</summary>
    public class DashboardPage : UserControl
    {
        readonly MainWindow _win;
        readonly StackPanel _instList = new StackPanel();
        readonly StackPanel _diagHost = new StackPanel();
        readonly TextBlock _heroTitle;
        readonly TextBlock _heroSub;
        FluentButton _btnStart, _btnStop, _btnRestart;
        TextBlock _statPid, _statMem, _statCpu, _statUp, _statPort, _statPlayers;
        ServerStatus _status;
        DateTime _statusAt = DateTime.MinValue;
        DispatcherTimer _timer;

        public DashboardPage(MainWindow win)
        {
            _win = win;
            var root = new Grid { Margin = new Thickness(18, 10, 18, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            // ---- 顶部 Hero ----
            var hero = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(20, 16, 20, 16),
                Margin = new Thickness(0, 0, 0, 12),
                Background = new LinearGradientBrush(
                    Color.FromArgb(0xEE, 0x2A, 0x3B, 0x6B), Color.FromArgb(0xEE, 0x3E, 0x2A, 0x5C), 30)
            };
            var heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition());
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var hl = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _heroTitle = Ui.Text("未选择实例", 21, Brushes.White, FontWeights.SemiBold);
            hl.Children.Add(_heroTitle);
            _heroSub = Ui.Text("导入一个服务端目录即可开始", 12, new SolidColorBrush(Color.FromArgb(0xCC, 255, 255, 255)));
            _heroSub.Margin = new Thickness(0, 4, 0, 0);
            hl.Children.Add(_heroSub);
            Grid.SetColumn(hl, 0); heroGrid.Children.Add(hl);

            var btnBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnStart = new FluentButton("启动", Glyph.Play, true);
            _btnStart.Margin = new Thickness(0, 0, 8, 0);
            _btnStart.Click += (s, e) => DoStart();
            _btnRestart = new FluentButton("重启", Glyph.Restart);
            _btnRestart.Margin = new Thickness(0, 0, 8, 0);
            _btnRestart.Click += (s, e) => { App.StopInstance(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; t.Tick += (a, b) => { t.Stop(); DoStart(); }; t.Start(); };
            _btnStop = new FluentButton("停止", Glyph.Stop);
            _btnStop.Click += (s, e) => { App.StopInstance(); _win.RefreshAll(); _win.Toast("已发送停止指令"); };
            btnBar.Children.Add(_btnStart); btnBar.Children.Add(_btnRestart); btnBar.Children.Add(_btnStop);
            Grid.SetColumn(btnBar, 1); heroGrid.Children.Add(btnBar);
            hero.Child = heroGrid;
            Grid.SetRow(hero, 0); root.Children.Add(hero);

            // ---- 主体两栏 ----
            var cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
            cols.ColumnDefinitions.Add(new ColumnDefinition());

            // 左：实例列表
            var leftCard = Ui.Card(BuildInstancePane(), new Thickness(0, 8, 0, 8));
            leftCard.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(leftCard, 0); cols.Children.Add(leftCard);

            // 右：状态 + 诊断
            var right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition());

            var statsCard = Ui.Card(BuildStats(), new Thickness(16, 12, 16, 12));
            statsCard.Margin = new Thickness(0, 0, 0, 12);
            Grid.SetRow(statsCard, 0); right.Children.Add(statsCard);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _diagHost.Margin = new Thickness(0, 0, 4, 0);
            scroll.Content = _diagHost;
            Grid.SetRow(scroll, 1); right.Children.Add(scroll);

            Grid.SetColumn(right, 1); cols.Children.Add(right);
            Grid.SetRow(cols, 1); root.Children.Add(cols);

            Content = root;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
            _timer.Tick += (s, e) => TickStats();
            _timer.Start();
        }

        UIElement BuildInstancePane()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());

            var head = new Grid { Margin = new Thickness(14, 12, 10, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = Ui.Text("我的服务器", 13, Theme.TextPrimary, FontWeights.SemiBold);
            Grid.SetColumn(t, 0); head.Children.Add(t);
            var add = new FluentButton(null, Glyph.Add, false, true) { Width = 32, Height = 28 };
            add.Click += (s, e) => ShowAddMenu();
            Grid.SetColumn(add, 1); head.Children.Add(add);
            Grid.SetRow(head, 0); g.Children.Add(head);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 0, 8, 8) };
            scroll.Content = _instList;
            Grid.SetRow(scroll, 1); g.Children.Add(scroll);
            return g;
        }

        void ShowAddMenu()
        {
            var dlg = new Window
            {
                Title = "添加服务器",
                Width = 460, Height = 300,
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = _win,
                FontFamily = Theme.FontFamily
            };
            var card = Ui.Card(null, new Thickness(20));
            card.CornerRadius = new CornerRadius(12);
            card.Effect = Theme.Shadow(28, 0.35, 4);
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text("添加服务器", 17, Theme.TextPrimary, FontWeights.SemiBold));
            var hint = Ui.Text("导入已有的开服包目录，或新建一个空实例。", 12, Theme.TextSecondary);
            hint.Margin = new Thickness(0, 6, 0, 16);
            sp.Children.Add(hint);

            var b1 = new FluentButton("导入开服包目录…", Glyph.Folder, true) { HorizontalAlignment = HorizontalAlignment.Stretch, Height = 40, Margin = new Thickness(0, 0, 0, 10) };
            b1.Click += (s, e) => { dlg.Close(); ImportFolderFlow(); };
            sp.Children.Add(b1);
            var b2 = new FluentButton("新建空实例", Glyph.Add) { HorizontalAlignment = HorizontalAlignment.Stretch, Height = 40 };
            b2.Click += (s, e) => { dlg.Close(); CreateEmptyFlow(); };
            sp.Children.Add(b2);
            var b3 = new FluentButton("取消", null, false, true) { HorizontalAlignment = HorizontalAlignment.Stretch, Height = 36, Margin = new Thickness(0, 10, 0, 0) };
            b3.Click += (s, e) => dlg.Close();
            sp.Children.Add(b3);
            card.Child = sp;
            dlg.Content = card;
            dlg.ShowDialog();
        }

        void ImportFolderFlow()
        {
            var path = PathPicker.PickFolder("选择服务端根目录（含 PocketMine-MP.phar 或 nukkit.jar）");
            if (path == null) return;
            var inst = App.ImportFolder(path);
            if (inst == null)
            {
                _win.Toast("目录里没找到 PocketMine(*.phar) 或 Nukkit(*.jar)，请确认选对了文件夹", false);
                return;
            }
            App.SelectInstance(inst.Id);
            _win.RefreshAll();
            _win.Toast("已导入：" + inst.Name);
        }

        void CreateEmptyFlow()
        {
            var name = TextPrompt.Ask("新建实例", "实例名称", "我的服务器");
            if (string.IsNullOrWhiteSpace(name)) return;
            var parent = App.Conf.InstancesRoot;
            Directory.CreateDirectory(parent);
            var inst = App.CreateInstance(name.Trim(), parent);
            App.SelectInstance(inst.Id);
            _win.RefreshAll();
            _win.Toast("已创建空实例，请把服务端文件放进 " + inst.Dir, false);
        }

        UIElement BuildStats()
        {
            var g = new Grid();
            for (int i = 0; i < 6; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            _statPid = StatCell(g, 0, Glyph.Chip, "PID", "—");
            _statCpu = StatCell(g, 1, Glyph.Clock, "CPU", "—");
            _statMem = StatCell(g, 2, Glyph.Home, "内存", "—");
            _statUp = StatCell(g, 3, Glyph.Refresh, "运行时长", "—");
            _statPlayers = StatCell(g, 4, Glyph.People, "在线玩家", "—");
            _statPort = StatCell(g, 5, Glyph.Globe, "端口", "—");
            return g;
        }

        TextBlock StatCell(Grid g, int col, string glyph, string label, string value)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 2, 8, 2) };
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(Ui.Icon(glyph, 12, Theme.TextTertiary));
            var lb = Ui.Text(label, 11, Theme.TextTertiary);
            lb.Margin = new Thickness(6, 0, 0, 0);
            top.Children.Add(lb);
            sp.Children.Add(top);
            var v = Ui.Text(value, 17, Theme.TextPrimary, FontWeights.SemiBold);
            v.Margin = new Thickness(0, 4, 0, 0);
            sp.Children.Add(v);
            Grid.SetColumn(sp, col); g.Children.Add(sp);
            return v;
        }

        public void Reload()
        {
            _instList.Children.Clear();
            // 按分组归类；未分组的实例排在最后
            var groups = new List<string>();
            foreach (var inst in App.Conf.Instances)
            {
                var g = (inst.Group ?? "").Trim();
                if (g.Length > 0 && !groups.Contains(g)) groups.Add(g);
            }
            groups.Sort(StringComparer.OrdinalIgnoreCase);
            bool hasUngrouped = App.Conf.Instances.Exists(x => string.IsNullOrWhiteSpace(x.Group));
            if (hasUngrouped) groups.Add("");   // 空字符串代表未分组

            bool multiGroup = groups.Count > 1;
            foreach (var gname in groups)
            {
                List<InstanceConfig> members = App.Conf.Instances.FindAll(x =>
                    string.Equals((x.Group ?? "").Trim(), gname, StringComparison.OrdinalIgnoreCase));

                if (multiGroup)
                {
                    var head = new Grid { Margin = new Thickness(6, 10, 6, 4) };
                    var title = Ui.Text(gname.Length == 0 ? "未分组" : gname, 10.5, Theme.TextTertiary, FontWeights.SemiBold);
                    head.Children.Add(title);
                    var cnt = Ui.Text(members.Count + " 个", 10, Theme.TextTertiary);
                    cnt.HorizontalAlignment = HorizontalAlignment.Right;
                    head.Children.Add(cnt);
                    _instList.Children.Add(head);
                }

                foreach (var inst in members)
                    _instList.Children.Add(InstanceRow(inst));
            }

            if (App.Conf.Instances.Count == 0)
            {
                var empty = new Border { Padding = new Thickness(12, 24, 12, 24) };
                var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                sp.Children.Add(Ui.Icon(Glyph.Add, 22, Theme.TextTertiary));
                var t = Ui.Text("还没有服务器", 12, Theme.TextSecondary);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Margin = new Thickness(0, 8, 0, 0);
                sp.Children.Add(t);
                empty.Child = sp;
                _instList.Children.Add(empty);
            }

            var a = App.Active;
            bool running = App.Runtime != null && App.Runtime.Running;
            _heroTitle.Text = a == null ? "未选择实例" : a.Name;
            if (a == null) _heroSub.Text = "导入一个服务端目录即可开始";
            else
            {
                var kind = a.Kind == "nukkit" ? "Nukkit (Java)" : "PocketMine (PHP)";
                _heroSub.Text = kind + " · " + a.Dir + (running ? "  ·  运行中" : "  ·  已停止");
            }
            _btnStart.IsEnabled = !running;
            _btnStart.Opacity = running ? 0.45 : 1;
            _btnStop.IsEnabled = running;
            _btnStop.Opacity = running ? 1 : 0.45;
            _btnRestart.IsEnabled = a != null;
            _btnRestart.Opacity = a != null ? 1 : 0.45;

            if (_statPort != null) _statPort.Text = a == null ? "—" : a.Port.ToString();
            BuildDiagnostics();
            TickStats();
        }

        Border InstanceRow(InstanceConfig inst)
        {
            bool sel = App.Active != null && App.Active.Id == inst.Id;
            bool run = sel && App.Runtime != null && App.Runtime.Running;
            var b = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 9, 10, 9),
                Margin = new Thickness(2, 2, 2, 2),
                Cursor = Cursors.Hand,
                Background = sel ? (Brush)Theme.AccentSoft : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                BorderBrush = sel ? new SolidColorBrush(Color.FromArgb(0x60, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)) : Brushes.Transparent
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ic = Ui.Icon(inst.Kind == "nukkit" ? Glyph.Chip : Glyph.Terminal, 15, sel ? Theme.AccentBrush : Theme.TextSecondary);
            Grid.SetColumn(ic, 0); g.Children.Add(ic);

            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Ui.Text(inst.Name, 12.5, Theme.TextPrimary, sel ? FontWeights.SemiBold : FontWeights.Normal));
            var sub = Ui.Text(run ? "运行中" : (string.IsNullOrEmpty(inst.Motd) ? Path.GetFileName(inst.Dir) : inst.Motd), 10.5, run ? Theme.Success : Theme.TextTertiary);
            sub.Margin = new Thickness(0, 2, 0, 0);
            sp.Children.Add(sub);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);

            var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = run ? Theme.Success : Theme.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(dot, 2); g.Children.Add(dot);

            b.Child = g;
            b.MouseEnter += (s, e) => { if (!sel) b.Background = new SolidColorBrush(Color.FromArgb(16, 255, 255, 255)); };
            b.MouseLeave += (s, e) => { if (!sel) b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += (s, e) => { App.SelectInstance(inst.Id); _win.RefreshAll(); };
            b.ContextMenu = InstanceMenu(inst);
            return b;
        }

        ContextMenu InstanceMenu(InstanceConfig inst)
        {
            var cm = new ContextMenu
            {
                Background = Theme.CardFill, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1),
                Padding = new Thickness(4), FontFamily = Theme.FontFamily
            };
            Action<string, string, Action> add = (label, glyph, act) =>
            {
                var mi = new MenuItem { Header = label, Foreground = Theme.TextPrimary, FontFamily = Theme.FontFamily, Background = Brushes.Transparent };
                mi.Click += (s, e) => act();
                cm.Items.Add(mi);
            };
            add("打开目录", Glyph.Folder, () => { try { System.Diagnostics.Process.Start("explorer.exe", inst.Dir); } catch { } });
            add("重命名", Glyph.Edit, () =>
            {
                var n = TextPrompt.Ask("重命名实例", "新名称", inst.Name);
                if (!string.IsNullOrWhiteSpace(n)) { inst.Name = n.Trim(); ConfigStore.Save(App.Conf); _win.RefreshAll(); }
            });
            add("设置分组", Glyph.Folder, () =>
            {
                var g = TextPrompt.Ask("设置分组", "分组名称（留空 = 未分组）", inst.Group ?? "");
                if (g == null) return;
                inst.Group = g.Trim();
                ConfigStore.Save(App.Conf);
                _win.RefreshAll();
                _win.Toast(inst.Group.Length == 0 ? "已移出分组" : "已归入分组「" + inst.Group + "」");
            });
            add("立即备份", Glyph.Shield, () =>
            {
                Scheduler.BackupNow(inst);
                _win.Toast("已开始后台备份：「" + inst.Name + "」");
            });
            add("重新扫描", Glyph.Refresh, () => { App.SelectInstance(inst.Id); App.RescanActive(); _win.Toast("已重新扫描"); });
            cm.Items.Add(new Separator());
            add("删除实例（保留文件）", Glyph.Delete, () => DeleteInstance(inst, false));
            add("删除实例和文件", Glyph.Delete, () => DeleteInstance(inst, true));
            return cm;
        }

        void DeleteInstance(InstanceConfig inst, bool withFiles)
        {
            if (App.Conf.ConfirmDestructive)
            {
                var msg = withFiles
                    ? "确定要删除实例「" + inst.Name + "」以及它目录下的所有文件吗？\n\n" + inst.Dir + "\n\n此操作不可撤销。"
                    : "确定要移除实例「" + inst.Name + "」吗？\n\n文件会保留在：" + inst.Dir;
                var r = MessageBox.Show(msg, "删除实例", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                if (r != MessageBoxResult.OK) return;
            }
            App.RemoveInstance(inst, withFiles);
            _win.RefreshAll();
            _win.Toast("已删除实例");
        }

        void DoStart()
        {
            if (App.Active == null) { _win.Toast("请先选择或导入一个服务器", false); return; }
            string err;
            if (!App.StartInstance(out err))
            {
                _win.Toast("启动失败：" + err, false);
                ShowStartFailure(err);
                return;
            }
            _win.RefreshAll();
            _win.Navigate("console");
        }

        void ShowStartFailure(string err)
        {
            var layout = App.Layout;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("启动失败：" + err);
            if (layout != null)
            {
                foreach (var w in layout.Warnings) sb.AppendLine("· " + w);
                if (layout.PhpDiag != null && layout.PhpDiag.Missing.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("PHP 依赖诊断（" + layout.PhpDiag.Machine + "）：");
                    foreach (var m in layout.PhpDiag.Missing) sb.AppendLine("  缺少 " + m.Module + " → " + m.Hint);
                }
            }
            MessageBox.Show(_win, sb.ToString(), "启动失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        void TickStats()
        {
            if (_statPid == null) return;
            var rt = App.Runtime;
            if (rt == null || !rt.Running)
            {
                _statPid.Text = "—"; _statCpu.Text = "—"; _statMem.Text = "—"; _statUp.Text = "—";
                return;
            }
            var s = rt.Sample();
            if (s == null) { _statPid.Text = "—"; return; }
            _statPid.Text = s.Pid.ToString();
            _statMem.Text = s.MemoryMb + " MB";
            _statCpu.Text = Math.Round(s.CpuTime.TotalSeconds, 1) + " s";
            var up = DateTime.Now - s.StartTime;
            _statUp.Text = string.Format("{0:00}:{1:00}:{2:00}", (int)up.TotalHours, up.Minutes, up.Seconds);

            RefreshPlayers();
        }

        volatile bool _pinging;

        /// <summary>
        /// 用 UDP ping 拿在线人数。必须放后台线程：
        /// 服务端未开时 UDP 要等满超时（1.2s），放 UI 线程会明显卡顿。
        /// </summary>
        void RefreshPlayers()
        {
            if (_pinging) return;
            if (_status != null && (DateTime.Now - _statusAt).TotalSeconds < 5)
            {
                ApplyPlayersText();
                return;
            }
            var a = App.Active;
            if (a == null) return;
            var port = a.Port > 0 ? a.Port : 19132;
            _pinging = true;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                ServerStatus st = null;
                try { st = ServerPinger.PingLocal(port); } catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _pinging = false;
                    _status = st;
                    _statusAt = DateTime.Now;
                    ApplyPlayersText();
                }));
            });
        }

        void ApplyPlayersText()
        {
            if (_statPlayers == null) return;
            if (_status == null) { _statPlayers.Text = "—"; return; }
            if (!_status.Online)
            {
                _statPlayers.Text = "—";
                _statPlayers.Foreground = Theme.TextTertiary;
                _statPlayers.ToolTip = _status.Error;
                return;
            }
            _statPlayers.Text = _status.PlayersText;
            _statPlayers.Foreground = _status.Players > 0 ? Theme.Success : Theme.TextPrimary;
            _statPlayers.ToolTip = "MOTD: " + _status.Motd + "\n版本: " + _status.Version
                + "\n延迟: " + _status.PingText;
        }

        // ---------------- 诊断 ----------------
        void BuildDiagnostics()
        {
            _diagHost.Children.Clear();
            var a = App.Active;
            if (a == null)
            {
                var startItems = new List<string> {
                    "1. 点左上角「+」→ 导入开服包目录",
                    "2. 选择含 PocketMine-MP.phar 的文件夹（例如 0.14.x开服包重制版\\PocketMine）",
                    "3. 程序会自动识别 PHP 运行时、入口文件与服务端配置",
                    "4. 点「启动」，控制台可实时输入服务端命令"
                };
                _diagHost.Children.Add(InfoCard("开始使用", startItems, Glyph.Info, (Brush)Theme.AccentBrush));
                return;
            }

            var L = App.Layout ?? ServerScanner.Scan(a.Dir);

            // 环境卡片
            var rows = new List<UIElement>();
            rows.Add(Kv("服务端类型", L.Kind == "nukkit" ? "Nukkit（Java 版服务端）" : "PocketMine-MP（PHP 版服务端）"));
            rows.Add(Kv("入口文件", L.EntryFound ? L.Entry : "未找到", L.EntryFound));
            if (L.Kind == "pocketmine")
            {
                rows.Add(Kv("PHP 解释器", L.PhpExe != null ? L.PhpExe : "未找到", L.PhpExe != null));
                if (L.PhpDiag != null)
                    rows.Add(Kv("PHP 架构", L.PhpDiag.IsValidPe ? L.PhpDiag.Machine : "未知", L.PhpDiag.IsValidPe));
            }
            else
            {
                rows.Add(Kv("Java 运行时", L.JavaExe != null ? L.JavaExe : "未找到", L.JavaExe != null));
            }
            rows.Add(Kv("MOTD", string.IsNullOrEmpty(L.Motd) ? "（未配置）" : L.Motd));
            rows.Add(Kv("端口 / 最大人数", L.Port + " / " + (L.MaxPlayers > 0 ? L.MaxPlayers.ToString() : "默认")));
            rows.Add(Kv("插件 / 世界", L.Plugins.Count + " 个插件 · " + L.Worlds.Count + " 个世界"));
            if (!string.IsNullOrEmpty(L.LaunchProbe))
                rows.Add(Kv("运行期探测", L.LaunchProbe, !L.LaunchProbe.StartsWith("正常") && !L.LaunchProbe.StartsWith("退出码 0")));

            _diagHost.Children.Add(InfoCard("运行环境", rows, Glyph.Shield,
                L.Warnings.Count == 0 ? Theme.Success : Theme.Warning));

            // 诊断结论
            if (L.Warnings.Count > 0)
            {
                var items = new List<string>();
                foreach (var w in L.Warnings) items.Add(w);
                _diagHost.Children.Add(InfoCard("需要注意", items, Glyph.Warning, (Brush)Theme.Warning));
            }

            // PHP 缺失依赖 → 给出实测结论 + 一键打开运行库目录
            if (L.PhpDiag != null && L.PhpDiag.Missing.Count > 0)
            {
                var fix = new FluentButton("安装运行库", Glyph.Download, true) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
                fix.Click += (s, e) => InstallRuntime(a.Dir);
                var openDir = new FluentButton("打开所在目录", Glyph.Folder, false, true) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 10, 0, 0) };
                openDir.Click += (s, e) =>
                {
                    var p = Path.GetFullPath(Path.Combine(a.Dir, @"..\windows开服的看这里"));
                    try
                    {
                        if (Directory.Exists(p)) System.Diagnostics.Process.Start("explorer.exe", p);
                        else System.Diagnostics.Process.Start("explorer.exe", a.Dir);
                    }
                    catch { }
                };
                var rescan = new FluentButton("重新扫描", Glyph.Refresh, false, true) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 10, 0, 0) };
                rescan.Click += (s, e) => { App.RescanActive(); _win.RefreshAll(); };

                var lines = new List<string>();
                lines.Add("实测：" + (string.IsNullOrEmpty(L.LaunchProbe) ? "（未执行）" : L.LaunchProbe));
                lines.Add("静态导入表声明但本机不存在的 DLL（" + L.PhpDiag.Missing.Count + " 个）：");
                lines.Add(string.Join("、", MissingNames(L.PhpDiag).ToArray()));
                lines.Add("这个 PHP 是 " + L.PhpDiag.Machine + " 版，需要同位数（"
                    + (L.PhpDiag.Is64Bit ? "64 位" : "32 位") + "）的 UCRT + VC++ 运行库。");
                lines.Add("点「安装运行库」会调用开服包自带的合集安装程序；装完点「重新扫描」复验。");

                var card = InfoCard("PHP 无法启动：运行库不完整", lines, Glyph.Warning, (Brush)Theme.Danger);
                var stack = (StackPanel)((Border)card).Child;
                var bar2 = new StackPanel { Orientation = Orientation.Horizontal };
                bar2.Children.Add(fix); bar2.Children.Add(openDir); bar2.Children.Add(rescan);
                stack.Children.Add(bar2);
                _diagHost.Children.Add(card);
            }
        }

        static List<string> MissingNames(PeDiagnostic d)
        {
            var l = new List<string>();
            foreach (var m in d.Missing) l.Add(m.Module);
            return l;
        }

        /// <summary>定位并运行开服包自带的 VC 运行库合集安装程序。</summary>
        void InstallRuntime(string instanceDir)
        {
            var candidates = new List<string>();
            foreach (var rel in new[] {
                @"..\windows开服的看这里",
                @"..",
                @"..\..",
                @"."
            })
            {
                try
                {
                    var d = Path.GetFullPath(Path.Combine(instanceDir, rel));
                    if (!Directory.Exists(d)) continue;
                    foreach (var f in Directory.GetFiles(d, "*运行库*.exe"))
                        if (!candidates.Contains(f)) candidates.Add(f);
                }
                catch { }
            }

            if (candidates.Count == 0)
            {
                var r = MessageBox.Show(_win,
                    "在开服包附近没找到 VC 运行库安装程序。\n\n要打开微软官方下载页面吗？\n"
                    + "（x86 版 PHP 需要 vc_redist.x86.exe）",
                    "未找到安装程序", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r == MessageBoxResult.Yes)
                {
                    try { System.Diagnostics.Process.Start("https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"); } catch { }
                }
                return;
            }

            var target = candidates[0];
            if (App.Conf.ConfirmDestructive)
            {
                var r = MessageBox.Show(_win,
                    "即将运行运行库安装程序：\n\n" + target
                    + "\n\n安装过程会弹出系统 UAC 提权窗口，需要你点「是」。\n安装完成后回到本页点「重新扫描」。\n\n继续吗？",
                    "安装运行库", MessageBoxButton.OKCancel, MessageBoxImage.Information);
                if (r != MessageBoxResult.OK) return;
            }
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
                _win.Toast("已启动安装程序，完成后请点「重新扫描」");
            }
            catch (Exception ex) { _win.Toast("无法启动安装程序：" + ex.Message, false); }
        }

        Border InfoCard(string title, IEnumerable<UIElement> rows, string glyph, Brush accent)
        {
            var sp = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            head.Children.Add(Ui.Icon(glyph, 14, accent));
            var t = Ui.Text(title, 13, Theme.TextPrimary, FontWeights.SemiBold);
            t.Margin = new Thickness(8, 0, 0, 0);
            head.Children.Add(t);
            sp.Children.Add(head);
            foreach (var r in rows) sp.Children.Add(r);
            var card = Ui.Card(sp, new Thickness(16, 14, 16, 14));
            card.Margin = new Thickness(0, 0, 0, 10);
            return card;
        }

        Border InfoCard(string title, IEnumerable<string> lines, string glyph, Brush accent)
        {
            var sp = new List<UIElement>();
            foreach (var l in lines)
            {
                var tb = Ui.Text(l, 12, Theme.TextSecondary);
                tb.TextWrapping = TextWrapping.Wrap;
                tb.Margin = new Thickness(0, 3, 0, 0);
                sp.Add(tb);
            }
            return InfoCard(title, sp, glyph, accent);
        }

        UIElement Kv(string k, string v, bool? ok = null)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var kt = Ui.Text(k, 12, Theme.TextTertiary);
            Grid.SetColumn(kt, 0); g.Children.Add(kt);
            var vt = Ui.Text(v, 12, ok == false ? Theme.Danger : Theme.TextPrimary);
            vt.TextWrapping = TextWrapping.Wrap;
            vt.TextTrimming = TextTrimming.None;
            Grid.SetColumn(vt, 1); g.Children.Add(vt);
            return g;
        }
    }
}
