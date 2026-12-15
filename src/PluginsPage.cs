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
    /// <summary>插件与配置：插件清单（可启用/禁用/删除）+ server.properties 图形化编辑。</summary>
    public class PluginsPage : UserControl
    {
        readonly MainWindow _win;
        readonly StackPanel _pluginList = new StackPanel();
        readonly StackPanel _propHost = new StackPanel();
        readonly TextBlock _pluginCount;
        readonly TextBlock _propPath;
        Dictionary<string, TextBox> _propBoxes = new Dictionary<string, TextBox>();
        string _propsPath;

        public PluginsPage(MainWindow win)
        {
            _win = win;
            var root = new Grid { Margin = new Thickness(18, 10, 18, 14) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });

            // ---- 左：插件 ----
            var leftWrap = new Grid();
            leftWrap.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftWrap.RowDefinitions.Add(new RowDefinition());
            var lh = new Grid { Margin = new Thickness(0, 0, 12, 10) };
            lh.ColumnDefinitions.Add(new ColumnDefinition());
            lh.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lsp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            lsp.Children.Add(Ui.Text("插件", 15, Theme.TextPrimary, FontWeights.SemiBold));
            _pluginCount = Ui.Text("", 11, Theme.TextTertiary);
            _pluginCount.Margin = new Thickness(0, 2, 0, 0);
            lsp.Children.Add(_pluginCount);
            Grid.SetColumn(lsp, 0); lh.Children.Add(lsp);
            var openPlugins = new FluentButton("打开目录", Glyph.Folder, false, true) { Height = 30 };
            openPlugins.Click += (s, e) => OpenDir("plugins");
            Grid.SetColumn(openPlugins, 1); lh.Children.Add(openPlugins);
            Grid.SetRow(lh, 0); leftWrap.Children.Add(lh);

            var pc = Ui.Card(null, new Thickness(6));
            pc.Margin = new Thickness(0, 0, 12, 0);
            var ps = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            ps.Content = _pluginList;
            pc.Child = ps;
            Grid.SetRow(pc, 1); leftWrap.Children.Add(pc);
            Grid.SetColumn(leftWrap, 0); root.Children.Add(leftWrap);

            // ---- 右：配置 ----
            var rightWrap = new Grid();
            rightWrap.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightWrap.RowDefinitions.Add(new RowDefinition());
            var rh = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            rh.ColumnDefinitions.Add(new ColumnDefinition());
            rh.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var rsp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            rsp.Children.Add(Ui.Text("服务器配置", 15, Theme.TextPrimary, FontWeights.SemiBold));
            _propPath = Ui.Text("server.properties", 11, Theme.TextTertiary);
            _propPath.Margin = new Thickness(0, 2, 0, 0);
            rsp.Children.Add(_propPath);
            Grid.SetColumn(rsp, 0); rh.Children.Add(rsp);
            var saveProps = new FluentButton("保存配置", Glyph.Save, true) { Height = 30 };
            saveProps.Click += (s, e) => SaveProperties();
            Grid.SetColumn(saveProps, 1); rh.Children.Add(saveProps);
            Grid.SetRow(rh, 0); rightWrap.Children.Add(rh);

            var ccard = Ui.Card(null, new Thickness(6));
            var cs = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            cs.Content = _propHost;
            ccard.Child = cs;
            Grid.SetRow(ccard, 1); rightWrap.Children.Add(ccard);
            Grid.SetColumn(rightWrap, 1); root.Children.Add(rightWrap);

            Content = root;
        }

        void OpenDir(string rel)
        {
            if (App.Active == null) return;
            var p = Path.Combine(App.Active.Dir, rel);
            try { if (Directory.Exists(p)) System.Diagnostics.Process.Start("explorer.exe", p); } catch { }
        }

        public void Reload()
        {
            _pluginList.Children.Clear();
            _propHost.Children.Clear();
            _propBoxes.Clear();

            if (App.Active == null)
            {
                _pluginCount.Text = "";
                _pluginList.Children.Add(Hint("先在仪表盘导入一个服务器"));
                _propHost.Children.Add(Hint("（未选择实例）"));
                return;
            }

            var L = App.Layout ?? ServerScanner.Scan(App.Active.Dir);
            int n = 0;
            foreach (var p in L.Plugins)
            {
                _pluginList.Children.Add(PluginRow(p));
                n++;
            }
            _pluginCount.Text = n == 0 ? "还没有安装插件（把 .phar 放进 plugins 目录）" : n + " 个插件";
            if (n == 0) _pluginList.Children.Add(Hint("把 .phar 插件文件放进 plugins 目录后点刷新"));

            LoadProperties(L);
        }

        Border Hint(string text)
        {
            var b = new Border { Padding = new Thickness(14, 18, 14, 18) };
            var t = Ui.Text(text, 11.5, Theme.TextTertiary);
            t.TextWrapping = TextWrapping.Wrap;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            b.Child = t;
            return b;
        }

        Border PluginRow(string fileName)
        {
            var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(2, 1, 2, 1) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var enabled = !fileName.StartsWith("_") && !fileName.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
                          && !fileName.StartsWith("[禁]", StringComparison.Ordinal);
            var ic = Ui.Icon(Glyph.Plugin, 14, enabled ? Theme.AccentBrush : Theme.TextTertiary);
            Grid.SetColumn(ic, 0); g.Children.Add(ic);

            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Path.GetFileNameWithoutExtension(fileName);
            sp.Children.Add(Ui.Text(name, 12.3, enabled ? Theme.TextPrimary : Theme.TextTertiary));
            long len = 0;
            try { len = new FileInfo(Path.Combine(App.Active.Dir, "plugins", fileName)).Length; } catch { }
            sp.Children.Add(Ui.Text((len / 1024) + " KB", 10.3, Theme.TextTertiary));
            Grid.SetColumn(sp, 1); g.Children.Add(sp);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var editBtn = new FluentButton(null, Glyph.Edit, false, true) { Width = 28, Height = 26 };
            editBtn.Click += (s, e) => OpenPluginConfig(name);
            buttons.Children.Add(editBtn);
            Grid.SetColumn(buttons, 2); g.Children.Add(buttons);

            b.Child = g;
            b.MouseEnter += (s, e) => b.Background = new SolidColorBrush(Color.FromArgb(16, 255, 255, 255));
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.ContextMenu = PluginMenu(fileName, enabled);
            return b;
        }

        ContextMenu PluginMenu(string fileName, bool enabled)
        {
            var cm = new ContextMenu { Background = Theme.CardFill, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), Padding = new Thickness(4), FontFamily = Theme.FontFamily };
            Action<string, Action> add = (label, act) =>
            {
                var mi = new MenuItem { Header = label, Foreground = Theme.TextPrimary, FontFamily = Theme.FontFamily };
                mi.Click += (s, e) => act();
                cm.Items.Add(mi);
            };
            var full = Path.Combine(App.Active.Dir, "plugins", fileName);
            add(enabled ? "禁用（重命名为 .disabled）" : "启用", () =>
            {
                try
                {
                    var dir = Path.GetDirectoryName(full);
                    if (enabled) File.Move(full, Path.Combine(dir, fileName + ".disabled"));
                    else File.Move(full, Path.Combine(dir, fileName.Replace(".disabled", "")));
                    App.RescanActive();
                    Reload();
                }
                catch (Exception ex) { _win.Toast("操作失败：" + ex.Message, false); }
            });
            add("删除", () =>
            {
                if (App.Conf.ConfirmDestructive &&
                    MessageBox.Show(_win, "删除插件「" + fileName + "」？", "删除", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                try { File.Delete(full); App.RescanActive(); Reload(); }
                catch (Exception ex) { _win.Toast("删除失败：" + ex.Message, false); }
            });
            return cm;
        }

        void OpenPluginConfig(string pluginName)
        {
            if (App.Active == null) return;
            var candidates = new List<string>();
            var pd = Path.Combine(App.Active.Dir, "plugins");
            foreach (var sub in new[] { pluginName, pluginName + "文件夹", "使用说明" })
            {
                var d = Path.Combine(pd, sub);
                if (Directory.Exists(d))
                    foreach (var f in Directory.GetFiles(d, "*.yml", SearchOption.AllDirectories)) candidates.Add(f);
            }
            foreach (var f in Directory.GetFiles(pd, "*.yml", SearchOption.TopDirectoryOnly))
                if (Path.GetFileNameWithoutExtension(f).IndexOf(pluginName, StringComparison.OrdinalIgnoreCase) >= 0) candidates.Add(f);
            candidates.Add(Path.Combine("plugins", "config.yml"));

            if (candidates.Count == 0)
            {
                _win.Toast("这个插件还没有生成配置文件（先启动一次服务器）", false);
                return;
            }
            var first = candidates[0];
            if (!File.Exists(first)) { _win.Toast("配置文件不存在：" + first, false); return; }
            new EditorWindow(first, _win).ShowDialog();
        }

        // ---------------- server.properties ----------------
        void LoadProperties(ServerLayout L)
        {
            _propsPath = Path.Combine(L.Dir, "server.properties");
            if (!File.Exists(_propsPath))
            {
                var alt = Path.Combine(L.Dir, "pocketmine.yml");
                if (File.Exists(alt)) _propsPath = alt;
                else
                {
                    _propPath.Text = "未找到 server.properties";
                    _propHost.Children.Add(Hint("服务端首次启动后会生成配置文件"));
                    return;
                }
            }
            _propPath.Text = _propsPath;

            string[] lines;
            try { lines = File.ReadAllLines(_propsPath, ServerScanner.DetectEncoding(_propsPath)); }
            catch (Exception ex) { _propHost.Children.Add(Hint("读取失败：" + ex.Message)); return; }

            // 关键项优先，其余随后
            var known = new List<string> { "motd", "server-port", "max-players", "gamemode", "difficulty", "level-name",
                "white-list", "enable-query", "pvp", "spawn-protection", "view-distance", "allow-flight", "online-mode",
                "announce-player-achievements", "level-type", "auto-save", "server-name", "enable-rcon" };
            var entries = new List<KeyValuePair<string, string>>();
            foreach (var line in lines)
            {
                var s = line.Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                int eq = s.IndexOf('=');
                if (eq <= 0) continue;
                entries.Add(new KeyValuePair<string, string>(s.Substring(0, eq).Trim(), s.Substring(eq + 1).Trim()));
            }
            entries.Sort((a, b) =>
            {
                int ia = known.IndexOf(a.Key.ToLowerInvariant()), ib = known.IndexOf(b.Key.ToLowerInvariant());
                if (ia < 0 && ib < 0) return string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
                if (ia < 0) return 1; if (ib < 0) return -1;
                return ia.CompareTo(ib);
            });

            foreach (var kv in entries)
                _propHost.Children.Add(PropRow(kv.Key, kv.Value));

            if (entries.Count == 0) _propHost.Children.Add(Hint("配置项为空"));
        }

        UIElement PropRow(string key, string value)
        {
            var g = new Grid { Margin = new Thickness(10, 4, 10, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var k = Ui.Text(key, 12, Theme.TextSecondary);
            k.FontFamily = Theme.MonoFont;
            Grid.SetColumn(k, 0); g.Children.Add(k);

            FrameworkElement editor;
            var lower = value.ToLowerInvariant();
            if (lower == "true" || lower == "false")
            {
                var sw = new FluentSwitch(lower == "true");
                sw.Toggled += v => { };
                sw.HorizontalAlignment = HorizontalAlignment.Left;
                editor = sw;
                _propBoxes[key] = MakeShadowBox(sw);
            }
            else
            {
                var tb = new TextBox
                {
                    Text = value, Height = 28, FontSize = 12, FontFamily = Theme.MonoFont,
                    Foreground = Theme.TextPrimary, Background = Theme.ControlFill,
                    BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1),
                    Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center,
                    CaretBrush = Theme.TextPrimary
                };
                editor = tb;
                _propBoxes[key] = tb;
            }
            Grid.SetColumn(editor, 1); g.Children.Add(editor);
            return g;
        }

        TextBox MakeShadowBox(FluentSwitch sw)
        {
            // 用隐藏 TextBox 承载布尔值，保存时统一读取
            var tb = new TextBox { Visibility = Visibility.Collapsed };
            sw.Toggled += v => tb.Text = v ? "true" : "false";
            tb.Text = sw.IsOn ? "true" : "false";
            var g = new Grid();
            g.Children.Add(sw);
            g.Children.Add(tb);
            return tb;
        }

        void SaveProperties()
        {
            if (_propsPath == null || !File.Exists(_propsPath)) { _win.Toast("没有可保存的配置文件", false); return; }
            try
            {
                var enc = ServerScanner.DetectEncoding(_propsPath);
                var lines = File.ReadAllLines(_propsPath, enc);
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in _propBoxes)
                {
                    var sw = FindSwitch(kv.Value);
                    map[kv.Key] = sw != null ? (sw.IsOn ? "true" : "false") : kv.Value.Text;
                }
                for (int i = 0; i < lines.Length; i++)
                {
                    var s = lines[i].Trim();
                    if (s.Length == 0 || s.StartsWith("#")) continue;
                    int eq = s.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = s.Substring(0, eq).Trim();
                    string nv;
                    if (map.TryGetValue(key, out nv)) lines[i] = key + "=" + nv;
                }
                File.WriteAllLines(_propsPath, lines, enc);
                App.RescanActive();
                _win.Toast("配置已保存（重启服务器后生效）");
            }
            catch (Exception ex) { _win.Toast("保存失败：" + ex.Message, false); }
        }

        static FluentSwitch FindSwitch(TextBox tb)
        {
            var parent = tb.Parent as Grid;
            if (parent == null) return null;
            foreach (var c in parent.Children)
                if (c is FluentSwitch) return (FluentSwitch)c;
            return null;
        }
    }
}
