using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace XuanFengDesk
{
    /// <summary>文件管理：浏览实例目录、双击编辑文本、新建/重命名/删除。</summary>
    public class FilesPage : UserControl
    {
        readonly MainWindow _win;
        readonly StackPanel _list = new StackPanel();
        readonly TextBlock _pathText;
        readonly TextBlock _metaText;
        string _cwd;

        public FilesPage(MainWindow win)
        {
            _win = win;
            var root = new Grid { Margin = new Thickness(18, 10, 18, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            var head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var hl = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hl.Children.Add(Ui.Text("文件管理", 15, Theme.TextPrimary, FontWeights.SemiBold));
            _metaText = Ui.Text("", 11, Theme.TextTertiary);
            _metaText.Margin = new Thickness(0, 2, 0, 0);
            hl.Children.Add(_metaText);
            Grid.SetColumn(hl, 0); head.Children.Add(hl);

            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            var bUp = new FluentButton("上级", Glyph.Up, false, true) { Height = 30, Margin = new Thickness(0, 0, 6, 0) };
            bUp.Click += (s, e) => NavUp();
            var bNew = new FluentButton("新建文件", Glyph.Add, false, true) { Height = 30, Margin = new Thickness(0, 0, 6, 0) };
            bNew.Click += (s, e) => NewFile();
            var bRef = new FluentButton("刷新", Glyph.Refresh, false, true) { Height = 30 };
            bRef.Click += (s, e) => Reload();
            tools.Children.Add(bUp); tools.Children.Add(bNew); tools.Children.Add(bRef);
            Grid.SetColumn(tools, 1); head.Children.Add(tools);
            Grid.SetRow(head, 0); root.Children.Add(head);

            // 面包屑路径
            var crumb = new Border
            {
                Background = Theme.ControlFill, CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 0, 10)
            };
            _pathText = Ui.Text("", 11.5, Theme.TextSecondary);
            _pathText.FontFamily = Theme.MonoFont;
            crumb.Child = _pathText;
            Grid.SetRow(crumb, 1); root.Children.Add(crumb);

            var card = Ui.Card(null, new Thickness(6));
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            scroll.Content = _list;
            card.Child = scroll;
            Grid.SetRow(card, 2); root.Children.Add(card);

            Content = root;
        }

        public void Reload()
        {
            if (App.Active == null)
            {
                _list.Children.Clear();
                _pathText.Text = "（未选择实例）";
                _metaText.Text = "";
                _list.Children.Add(EmptyHint("先在仪表盘导入一个服务器"));
                return;
            }
            if (_cwd == null || !Directory.Exists(_cwd))
                _cwd = App.Active.Dir;

            _pathText.Text = _cwd;
            _list.Children.Clear();

            List<string> dirs = new List<string>(), files = new List<string>();
            try
            {
                dirs.AddRange(Directory.GetDirectories(_cwd));
                files.AddRange(Directory.GetFiles(_cwd));
                dirs.Sort(StringComparer.OrdinalIgnoreCase);
                files.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                _list.Children.Add(EmptyHint("无法读取目录：" + ex.Message));
                return;
            }
            _metaText.Text = dirs.Count + " 个文件夹 · " + files.Count + " 个文件";

            foreach (var d in dirs)
                _list.Children.Add(Row(d, true));
            foreach (var f in files)
                _list.Children.Add(Row(f, false));

            if (dirs.Count + files.Count == 0)
                _list.Children.Add(EmptyHint("这个目录是空的"));
        }

        Border EmptyHint(string text)
        {
            var b = new Border { Padding = new Thickness(16, 26, 16, 26) };
            var t = Ui.Text(text, 12, Theme.TextTertiary);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            b.Child = t;
            return b;
        }

        Border Row(string full, bool isDir)
        {
            var name = Path.GetFileName(full);
            var b = new Border
            {
                CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(2, 1, 2, 1), Background = Brushes.Transparent, Cursor = Cursors.Hand
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ic = Ui.Icon(isDir ? Glyph.Folder : FileGlyph(name), 14, isDir ? Theme.AccentBrush : Theme.TextTertiary);
            Grid.SetColumn(ic, 0); g.Children.Add(ic);

            var t = Ui.Text(name, 12.5, Theme.TextPrimary);
            Grid.SetColumn(t, 1); g.Children.Add(t);

            var meta = "";
            try
            {
                if (!isDir)
                {
                    var fi = new FileInfo(full);
                    meta = FormatSize(fi.Length) + " · " + fi.LastWriteTime.ToString("MM-dd HH:mm");
                }
                else meta = "文件夹";
            }
            catch { }
            var mt = Ui.Text(meta, 10.5, Theme.TextTertiary);
            Grid.SetColumn(mt, 2); g.Children.Add(mt);

            b.Child = g;
            b.MouseEnter += (s, e) => b.Background = new SolidColorBrush(Color.FromArgb(16, 255, 255, 255));
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) =>
            {
                if (isDir) { _cwd = full; Reload(); }
                else OpenFile(full);
            };
            b.ContextMenu = RowMenu(full, isDir);
            return b;
        }

        static string FileGlyph(string name)
        {
            var e = Path.GetExtension(name).ToLowerInvariant();
            if (e == ".phar" || e == ".jar" || e == ".exe" || e == ".dll") return Glyph.Chip;
            if (e == ".yml" || e == ".yaml" || e == ".properties" || e == ".txt" || e == ".json" || e == ".ini" || e == ".log" || e == ".conf") return Glyph.Document;
            if (e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".webp" || e == ".gif") return Glyph.Search;
            return Glyph.Document;
        }

        static string FormatSize(long n)
        {
            if (n < 1024) return n + " B";
            if (n < 1024 * 1024) return (n / 1024.0).ToString("0.0") + " KB";
            if (n < 1024L * 1024 * 1024) return (n / 1024.0 / 1024).ToString("0.0") + " MB";
            return (n / 1024.0 / 1024 / 1024).ToString("0.00") + " GB";
        }

        ContextMenu RowMenu(string full, bool isDir)
        {
            var cm = new ContextMenu { Background = Theme.CardFill, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), Padding = new Thickness(4), FontFamily = Theme.FontFamily };
            Action<string, Action> add = (label, act) =>
            {
                var mi = new MenuItem { Header = label, Foreground = Theme.TextPrimary, FontFamily = Theme.FontFamily };
                mi.Click += (s, e) => act();
                cm.Items.Add(mi);
            };
            if (!isDir) add("编辑", () => OpenFile(full));
            add("在资源管理器中显示", () => { try { System.Diagnostics.Process.Start("explorer.exe", isDir ? full : "/select,\"" + full + "\""); } catch { } });
            add("重命名", () =>
            {
                var n = TextPrompt.Ask("重命名", "新名称", Path.GetFileName(full));
                if (string.IsNullOrWhiteSpace(n)) return;
                try
                {
                    var dst = Path.Combine(Path.GetDirectoryName(full), n.Trim());
                    if (isDir) Directory.Move(full, dst); else File.Move(full, dst);
                    Reload();
                }
                catch (Exception ex) { _win.Toast("重命名失败：" + ex.Message, false); }
            });
            add("删除", () =>
            {
                if (App.Conf.ConfirmDestructive)
                {
                    var r = MessageBox.Show(_win, "确定删除「" + Path.GetFileName(full) + "」吗？", "删除", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                    if (r != MessageBoxResult.OK) return;
                }
                try
                {
                    if (isDir) Directory.Delete(full, true); else File.Delete(full);
                    Reload();
                }
                catch (Exception ex) { _win.Toast("删除失败：" + ex.Message, false); }
            });
            return cm;
        }

        void NavUp()
        {
            if (_cwd == null) return;
            var p = Path.GetDirectoryName(_cwd);
            if (string.IsNullOrEmpty(p)) return;
            if (App.Active != null && !p.StartsWith(App.Active.Dir, StringComparison.OrdinalIgnoreCase)) return;
            _cwd = p;
            Reload();
        }

        void NewFile()
        {
            if (_cwd == null) return;
            var n = TextPrompt.Ask("新建文件", "文件名（含扩展名）", "config.yml");
            if (string.IsNullOrWhiteSpace(n)) return;
            try
            {
                var p = Path.Combine(_cwd, n.Trim());
                if (!File.Exists(p)) File.WriteAllText(p, "", new UTF8Encoding(false));
                Reload();
                OpenFile(p);
            }
            catch (Exception ex) { _win.Toast("创建失败：" + ex.Message, false); }
        }

        void OpenFile(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (fi.Length > 4 * 1024 * 1024)
                {
                    _win.Toast("文件大于 4 MB，用系统默认程序打开", false);
                    System.Diagnostics.Process.Start(path);
                    return;
                }
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif" || ext == ".webp" || ext == ".ico")
                {
                    System.Diagnostics.Process.Start(path);
                    return;
                }
                var w = new EditorWindow(path, _win);
                w.ShowDialog();
                Reload();
            }
            catch (Exception ex) { _win.Toast("打开失败：" + ex.Message, false); }
        }
    }

    /// <summary>独立文本编辑器窗口（保留 BOM/GBK 原编码写回）。</summary>
    public class EditorWindow : Window
    {
        readonly string _path;
        readonly TextBox _box;
        readonly Encoding _enc;
        bool _dirty;

        public EditorWindow(string path, Window owner)
        {
            _path = path;
            Title = Path.GetFileName(path) + " — 编辑器";
            Width = 900; Height = 640;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; Owner = owner;
            FontFamily = Theme.FontFamily;

            var card = Ui.Card(null, new Thickness(0));
            card.CornerRadius = new CornerRadius(12);
            card.Effect = Theme.Shadow(30, 0.4, 5);

            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var bar = new Grid { Margin = new Thickness(14, 0, 8, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ft = Ui.Text(Path.GetFileName(path), 12.5, Theme.TextPrimary, FontWeights.SemiBold);
            Grid.SetColumn(ft, 0); bar.Children.Add(ft);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var save = new FluentButton("保存", Glyph.Save, true) { Height = 28, Margin = new Thickness(0, 0, 6, 0) };
            save.Click += (s, e) => Save();
            var close = new FluentButton(null, Glyph.Close, false, true) { Width = 32, Height = 28 };
            close.Click += (s, e) => Close();
            btns.Children.Add(save); btns.Children.Add(close);
            Grid.SetColumn(btns, 1); bar.Children.Add(btns);
            Grid.SetRow(bar, 0); g.Children.Add(bar);

            string text = "";
            _enc = Encoding.UTF8;
            try
            {
                _enc = ServerScanner.DetectEncoding(path);
                text = File.ReadAllText(path, _enc);
            }
            catch (Exception ex) { text = "// 读取失败：" + ex.Message; }

            _box = new TextBox
            {
                Text = text, AcceptsReturn = true, AcceptsTab = true,
                FontFamily = Theme.MonoFont, FontSize = 13,
                Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6)),
                BorderThickness = new Thickness(0), Padding = new Thickness(12),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                CaretBrush = Theme.AccentBrush,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            _box.TextChanged += (s, e) => { _dirty = true; UpdateTitle(); };
            Grid.SetRow(_box, 1); g.Children.Add(_box);

            var status = new Border { Padding = new Thickness(14, 6, 14, 8), Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)) };
            var st = Ui.Text(_enc.WebName.ToUpperInvariant() + " · " + path, 10.5, Theme.TextTertiary);
            status.Child = st;
            Grid.SetRow(status, 2); g.Children.Add(status);

            card.Child = g;
            Content = card;

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Save(); e.Handled = true; }
                else if (e.Key == Key.Escape) Close();
            };
            Closing += (s, e) =>
            {
                if (!_dirty) return;
                var r = MessageBox.Show(this, "文件有未保存的修改，要保存吗？", "编辑器", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (r == MessageBoxResult.Cancel) e.Cancel = true;
                else if (r == MessageBoxResult.Yes) Save();
            };
        }

        void UpdateTitle() { Title = (_dirty ? "*" : "") + Path.GetFileName(_path) + " — 编辑器"; }

        void Save()
        {
            try
            {
                File.WriteAllText(_path, _box.Text, _enc);
                _dirty = false;
                UpdateTitle();
            }
            catch (Exception ex) { MessageBox.Show(this, "保存失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
