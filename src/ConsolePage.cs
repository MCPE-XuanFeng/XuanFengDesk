using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace XuanFengDesk
{
    /// <summary>
    /// 实时日志面板：用于承载 PocketMine / Nukkit 的标准输出。
    /// 原版安卓端要靠 busybox 造 PTY 才能让 Mencraft 的 CommandReader 读到命令，
    /// Windows 下进程本身就有实名控制台管道，直接写 stdin 即可，这点是本移植的关键简化。
    /// </summary>
    public class ConsoleView : Border
    {
        readonly RichTextBox _box;
        readonly ScrollViewer _scroll;
        public bool AutoScroll = true;
        int _lines;
        public int MaxLines = 20000;

        static readonly RegexStore Rx = new RegexStore();

        sealed class RegexStore
        {
            public readonly System.Text.RegularExpressions.Regex Ansi =
                new System.Text.RegularExpressions.Regex(@"\x1B\[([0-9;]*)m", System.Text.RegularExpressions.RegexOptions.Compiled);
        }

        public ConsoleView()
        {
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16));
            CornerRadius = new CornerRadius(10);
            BorderBrush = Theme.StrokeSoft;
            BorderThickness = new Thickness(1);
            _box = new RichTextBox
            {
                IsReadOnly = true,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6)),
                FontFamily = Theme.MonoFont,
                FontSize = 12.2,
                Padding = new Thickness(12, 10, 12, 10),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                SelectionBrush = Theme.AccentBrush,
                IsDocumentEnabled = false
            };
            var dp = (Paragraph)_box.Document.Blocks.FirstBlock;
            if (dp != null) { dp.Margin = new Thickness(0); dp.LineHeight = 17; }
            // RichTextBox 默认带一个空段落，清掉以免干扰行数统计与过滤
            _box.Document.Blocks.Clear();
            _scroll = (ScrollViewer)_box.Template.FindName("PART_ContentHost", _box);
            Child = _box;
            _box.Loaded += (s, e) => { };
        }

        public void Clear()
        {
            _box.Document.Blocks.Clear();
            _lines = 0;
        }

        Paragraph Para()
        {
            // 每行独立成段：按行过滤（搜索）才能生效。
            // v1.0 是把所有行追加进同一个 Paragraph，虽然渲染更省但无法逐行折叠。
            var p = new Paragraph { Margin = new Thickness(0), LineHeight = 17 };
            _box.Document.Blocks.Add(p);
            return p;
        }

        /// <summary>追加一行（带简易 ANSI SGR 颜色解析；PocketMine 的 --enable-ansi 输出会被正确着色）。</summary>
        public void Append(string line, bool isSystem = false)
        {
            var p = Para();
            var ts = DateTime.Now.ToString("HH:mm:ss");
            var stamp = new Run(" " + ts + " ") { Foreground = new SolidColorBrush(Color.FromRgb(0x63, 0x63, 0x68)), FontSize = 11 };
            p.Inlines.Add(stamp);

            if (isSystem)
            {
                p.Inlines.Add(new Run(line) { Foreground = new SolidColorBrush(Color.FromRgb(0x8F, 0xB4, 0xF5)) });
            }
            else
            {
                var fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6));
                var bg = (Brush)null;
                bool bold = false;
                int last = 0;
                var src = line ?? "";
                foreach (System.Text.RegularExpressions.Match m in Rx.Ansi.Matches(src))
                {
                    if (m.Index > last)
                        p.Inlines.Add(new Run(src.Substring(last, m.Index - last)) { Foreground = fg, Background = bg ?? Brushes.Transparent, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal });
                    ApplySgr(m.Groups[1].Value, ref fg, ref bg, ref bold);
                    last = m.Index + m.Length;
                }
                if (last < src.Length)
                    p.Inlines.Add(new Run(src.Substring(last)) { Foreground = fg, Background = bg ?? Brushes.Transparent, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal });
            }

            p.Inlines.Add(new LineBreak());
            _lines++;

            if (_lines > MaxLines)
            {
                // 砍掉最早一半，避免文档无限增长拖慢渲染（现在一段一行，按段落数裁剪即可）
                var blocks = _box.Document.Blocks;
                int keep = MaxLines / 2;
                var all = new List<Block>();
                foreach (var b in blocks) all.Add(b);
                int remove = all.Count - keep;
                if (remove > 0)
                {
                    for (int i = 0; i < remove && i < all.Count; i++) blocks.Remove(all[i]);
                    _lines = blocks.Count;
                }
            }

            if (AutoScroll)
            {
                try { _box.ScrollToEnd(); } catch { }
            }
        }

        static readonly Color[] Palette16 = {
            Color.FromRgb(0x1E,0x1E,0x1E), Color.FromRgb(0xCD,0x31,0x31), Color.FromRgb(0x0D,0xBC,0x79), Color.FromRgb(0xE5,0xE5,0x10),
            Color.FromRgb(0x24,0x72,0xC8), Color.FromRgb(0xBC,0x3F,0xBC), Color.FromRgb(0x11,0xA8,0xCD), Color.FromRgb(0xE5,0xE5,0xE5),
            Color.FromRgb(0x66,0x66,0x66), Color.FromRgb(0xF1,0x4C,0x4C), Color.FromRgb(0x23,0xD1,0x8B), Color.FromRgb(0xF3,0xF3,0x4A),
            Color.FromRgb(0x3B,0x8E,0xEA), Color.FromRgb(0xD6,0x70,0xD6), Color.FromRgb(0x29,0xB8,0xDB), Color.FromRgb(0xFF,0xFF,0xFF)
        };

        static void ApplySgr(string spec, ref SolidColorBrush fg, ref Brush bg, ref bool bold)
        {
            if (string.IsNullOrEmpty(spec)) { fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6)); bg = null; bold = false; return; }
            var parts = spec.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                int c;
                if (!int.TryParse(parts[i], out c) || parts[i] == "") c = 0;
                if (c == 0) { fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6)); bg = null; bold = false; }
                else if (c == 1) bold = true;
                else if (c == 22) bold = false;
                else if (c >= 30 && c <= 37) fg = new SolidColorBrush(Palette16[c - 30]);
                else if (c >= 90 && c <= 97) fg = new SolidColorBrush(Palette16[c - 90 + 8]);
                else if (c >= 40 && c <= 47) bg = new SolidColorBrush(Palette16[c - 40]);
                else if (c >= 100 && c <= 107) bg = new SolidColorBrush(Palette16[c - 100 + 8]);
                else if (c == 38 && i + 1 < parts.Length)
                {
                    if (parts[i + 1] == "5" && i + 2 < parts.Length)
                    {
                        int idx; int.TryParse(parts[i + 2], out idx);
                        fg = new SolidColorBrush(Color256(idx)); i += 2;
                    }
                    else if (parts[i + 1] == "2" && i + 4 < parts.Length)
                    {
                        int r, g, b;
                        int.TryParse(parts[i + 2], out r); int.TryParse(parts[i + 3], out g); int.TryParse(parts[i + 4], out b);
                        fg = new SolidColorBrush(Color.FromRgb((byte)r, (byte)g, (byte)b)); i += 4;
                    }
                }
            }
        }

        static Color Color256(int i)
        {
            if (i < 16) return Palette16[i];
            if (i >= 232) { byte v = (byte)(8 + (i - 232) * 10); return Color.FromRgb(v, v, v); }
            int n = i - 16;
            int r = n / 36, g = (n % 36) / 6, b = n % 6;
            Func<int, byte> f = x => (byte)(x == 0 ? 0 : 55 + x * 40);
            return Color.FromRgb(f(r), f(g), f(b));
        }

        public string GetText()
        {
            var r = new TextRange(_box.Document.ContentStart, _box.Document.ContentEnd);
            return r.Text;
        }

        /// <summary>
        /// 按关键字过滤：命中行保持原样，未命中行折叠。
        /// WPF 的 Paragraph 没有 Visibility / Opacity，FontSize 也不允许 0，
        /// 因此用「极小字号 + 极小行高」实现折叠，恢复时写回正常值。
        /// </summary>
        public int ApplyFilter(string keyword)
        {
            bool empty = string.IsNullOrWhiteSpace(keyword);
            var lower = empty ? null : keyword.Trim().ToLowerInvariant();
            int hit = 0;

            foreach (var block in _box.Document.Blocks)
            {
                var p = block as Paragraph;
                if (p == null) continue;
                string text = new TextRange(p.ContentStart, p.ContentEnd).Text ?? "";
                bool match = empty || text.ToLowerInvariant().Contains(lower);
                if (match)
                {
                    hit++;
                    p.FontSize = NormalFontSize;
                    p.LineHeight = NormalLineHeight;
                }
                else
                {
                    p.FontSize = 0.2;
                    p.LineHeight = 0.2;
                }
            }
            return hit;
        }

        /// <summary>把所有段落恢复正常显示。</summary>
        public void ClearFilter()
        {
            foreach (var block in _box.Document.Blocks)
            {
                var p = block as Paragraph;
                if (p == null) continue;
                p.FontSize = NormalFontSize;
                p.LineHeight = NormalLineHeight;
            }
        }

        const double NormalFontSize = 12.2;
        const double NormalLineHeight = 17;

        public int LineCount { get { return _box.Document.Blocks.Count; } }
    }

    /// <summary>控制台页：日志 + 命令输入 + 快捷指令。</summary>
    public class ConsolePage : UserControl
    {
        readonly MainWindow _win;
        readonly ConsoleView _view = new ConsoleView();
        readonly TextBox _input;
        readonly Border _promptWrap;
        readonly TextBox _search;
        readonly List<string> _hist = new List<string>();
        int _histIdx = -1;
        string _lastInstanceId;

        void ApplySearch()
        {
            var kw = _search.Text;
            if (string.IsNullOrWhiteSpace(kw))
            {
                _view.ClearFilter();
                return;
            }
            int hit = _view.ApplyFilter(kw);
            _win.ShowStatusHint("过滤「" + kw.Trim() + "」· 命中 " + hit + " 行");
        }

        public ConsolePage(MainWindow win)
        {
            _win = win;
            var root = new Grid { Margin = new Thickness(18, 10, 18, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 工具条
            var bar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(Ui.Text("服务器控制台", 15, Theme.TextPrimary, FontWeights.SemiBold));
            var badge = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(10, 0, 0, 0), Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255))
            };
            badge.Child = Ui.Text("实时 stdout / stderr", 10.5, Theme.TextTertiary);
            left.Children.Add(badge);
            Grid.SetColumn(left, 0); bar.Children.Add(left);

            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            var wrapSwitch = new FluentSwitch(App.Conf.AutoScroll);
            wrapSwitch.Toggled += v => { _view.AutoScroll = v; App.Conf.AutoScroll = v; ConfigStore.Save(App.Conf); };
            var wrapLbl = Ui.Text("自动滚动", 11.5, Theme.TextSecondary);
            wrapLbl.Margin = new Thickness(0, 0, 8, 0);
            tools.Children.Add(wrapLbl);
            tools.Children.Add(wrapSwitch);

            // 搜索框
            var searchWrap = new Border
            {
                Background = Theme.ControlFill, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(14, 0, 6, 0), Height = 30, Width = 170
            };
            var sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            sg.ColumnDefinitions.Add(new ColumnDefinition());
            var sic = Ui.Icon(Glyph.Search, 12, Theme.TextTertiary);
            Grid.SetColumn(sic, 0); sg.Children.Add(sic);
            _search = new TextBox
            {
                FontSize = 12, Foreground = Theme.TextPrimary, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), CaretBrush = Theme.TextSecondary,
                VerticalContentAlignment = VerticalAlignment.Center, FontFamily = Theme.FontFamily
            };
            _search.TextChanged += (s, e) => ApplySearch();
            _search.KeyDown += (s, e) => { if (e.Key == Key.Escape) { _search.Clear(); } };
            Grid.SetColumn(_search, 1); sg.Children.Add(_search);
            searchWrap.Child = sg;
            tools.Children.Add(searchWrap);

            var btnClear = new FluentButton("清屏", Glyph.Delete, false, true) { Margin = new Thickness(2, 0, 6, 0), Height = 30 };
            btnClear.Click += (s, e) => { _view.Clear(); App.ClearLog(); };
            tools.Children.Add(btnClear);
            var btnSave = new FluentButton("导出日志", Glyph.Save, false, true) { Height = 30 };
            btnSave.Click += (s, e) => SaveLog();
            tools.Children.Add(btnSave);
            Grid.SetColumn(tools, 1); bar.Children.Add(tools);
            Grid.SetRow(bar, 0); root.Children.Add(bar);

            // 日志主体
            _view.AutoScroll = App.Conf.AutoScroll;
            _view.MaxLines = Math.Max(2000, App.Conf.LogBufferLines);
            Grid.SetRow(_view, 1); root.Children.Add(_view);

            // 命令输入区
            _promptWrap = new Border
            {
                Background = Theme.CardFill, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 8, 6),
                Margin = new Thickness(0, 10, 0, 0)
            };
            var ig = new Grid();
            ig.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ig.ColumnDefinitions.Add(new ColumnDefinition());
            ig.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var chevron = Ui.Icon(Glyph.Chevron, 12, Theme.AccentBrush);
            chevron.Margin = new Thickness(2, 0, 8, 0);
            Grid.SetColumn(chevron, 0); ig.Children.Add(chevron);

            _input = new TextBox
            {
                FontFamily = Theme.MonoFont, FontSize = 13, Foreground = Theme.TextPrimary,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                CaretBrush = Theme.AccentBrush, VerticalContentAlignment = VerticalAlignment.Center,
                Height = 30
            };
            _input.KeyDown += InputKeyDown;
            Grid.SetColumn(_input, 1); ig.Children.Add(_input);

            var send = new FluentButton("执行", Glyph.Play, true) { Height = 30, Margin = new Thickness(8, 0, 0, 0) };
            send.Click += (s, e) => Submit();
            Grid.SetColumn(send, 2); ig.Children.Add(send);

            _promptWrap.Child = ig;
            _promptWrap.MouseLeftButtonUp += (s, e) => _input.Focus();

            // 快捷命令
            var quick = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            int gi = 0;
            foreach (var cmd in new[] { "stop", "list", "say 你好，世界", "version", "plugins", "help", "seed", "time set 0", "gamerule keepInventory true" })
            {
                var b = ChipButton(cmd);
                b.Margin = new Thickness(gi++ == 0 ? 0 : 6, 0, 0, 0);
                quick.Children.Add(b);
            }
            var bottom = new StackPanel();
            bottom.Children.Add(_promptWrap);
            bottom.Children.Add(quick);
            Grid.SetRow(bottom, 2); root.Children.Add(bottom);

            Content = root;

            // 回填已有日志
            foreach (var l in App.SnapshotLog()) _view.Append(l);
            App.ServerOutput += OnOutput;
            Unloaded += (s, e) => App.ServerOutput -= OnOutput;
        }

        void OnOutput(string id, string line)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => OnOutput(id, line))); return; }
            // 多实例并行后，只显示当前选中实例的输出
            var cur = App.Active != null ? App.Active.Id : null;
            if (!string.Equals(id, cur, StringComparison.OrdinalIgnoreCase)) return;
            bool system = line.StartsWith("══") || line.StartsWith("解释器：") || line.StartsWith("入口：") || line.StartsWith("──") || line.StartsWith("启动失败") || line.StartsWith("⚠");
            _view.Append(line, system);
        }

        /// <summary>切换实例时，重新灌入该实例自己的日志缓冲。</summary>
        public void SyncInstance()
        {
            var cur = App.Active != null ? App.Active.Id : null;
            if (string.Equals(cur, _lastInstanceId, StringComparison.OrdinalIgnoreCase)) return;
            _lastInstanceId = cur;
            _view.Clear();
            foreach (var l in App.SnapshotLog(cur))
            {
                bool system = l.StartsWith("══") || l.StartsWith("解释器：") || l.StartsWith("入口：") || l.StartsWith("──") || l.StartsWith("启动失败") || l.StartsWith("⚠");
                _view.Append(l, system);
            }
            if (_search != null && !string.IsNullOrWhiteSpace(_search.Text)) ApplySearch();
        }

        void InputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { Submit(); e.Handled = true; }
            else if (e.Key == Key.Up && _hist.Count > 0)
            {
                _histIdx = _histIdx <= 0 ? _hist.Count - 1 : _histIdx - 1;
                _input.Text = _hist[_histIdx];
                _input.CaretIndex = _input.Text.Length;
                e.Handled = true;
            }
            else if (e.Key == Key.Down && _hist.Count > 0)
            {
                _histIdx = (_histIdx + 1) % _hist.Count;
                _input.Text = _hist[_histIdx];
                _input.CaretIndex = _input.Text.Length;
                e.Handled = true;
            }
        }

        void Submit()
        {
            var t = (_input.Text ?? "").Trim();
            if (t.Length == 0) return;
            _hist.Add(t);
            _histIdx = _hist.Count;
            _input.Clear();
            var rt = App.Runtime;
            if (rt == null || !rt.Running)
            {
                _view.Append("服务器未运行，命令被丢弃：" + t, true);
                _win.Toast("服务器未运行", false);
                return;
            }
            _view.Append("» " + t, true);
            App.SendCommand(t);
        }

        FluentButton ChipButton(string cmd)
        {
            var b = new FluentButton(cmd, null, false, false) { Height = 26, FontSize = 11 };
            b.Click += (s, e) =>
            {
                _input.Text = cmd;
                _input.CaretIndex = cmd.Length;
                _input.Focus();
            };
            return b;
        }

        void SaveLog()
        {
            try
            {
                var dir = Path.Combine(ConfigStore.AppDataDir, "logs");
                Directory.CreateDirectory(dir);
                var name = (App.Active != null ? App.Active.Name : "console").Replace(" ", "_");
                var p = Path.Combine(dir, name + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
                File.WriteAllText(p, _view.GetText(), new UTF8Encoding(false));
                _win.Toast("已导出：" + p);
                try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + p + "\""); } catch { }
            }
            catch (Exception ex) { _win.Toast("导出失败：" + ex.Message, false); }
        }

        public void AppPublish()
        {
            var d = App.SnapshotLog();
            _view.Clear();
            foreach (var l in d) _view.Append(l);
        }
    }
}
