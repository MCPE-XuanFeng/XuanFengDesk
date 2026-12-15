using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace XuanFengDesk
{
    /// <summary>备份与还原页：创建/列出/还原/删除实例备份。</summary>
    public class BackupPage : UserControl
    {
        readonly MainWindow _win;
        readonly StackPanel _list = new StackPanel();
        readonly TextBlock _meta;
        readonly FluentSwitch _incBinaries;
        readonly FluentSwitch _incWorlds;
        readonly FluentButton _btnCreate;
        readonly ProgressBar _bar;
        readonly TextBlock _progressText;
        bool _busy;

        public BackupPage(MainWindow win)
        {
            _win = win;
            var root = new Grid { Margin = new Thickness(18, 10, 18, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            // 顶部：标题 + 选项 + 按钮
            var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(Ui.Text("备份与还原", 15, Theme.TextPrimary, FontWeights.SemiBold));
            _meta = Ui.Text("", 11, Theme.TextTertiary);
            _meta.Margin = new Thickness(0, 2, 0, 0);
            left.Children.Add(_meta);
            Grid.SetColumn(left, 0); head.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _incBinaries = new FluentSwitch(false);
            var lb1 = Ui.Text("含服务端内核", 11.5, Theme.TextSecondary);
            lb1.Margin = new Thickness(0, 0, 6, 0);
            right.Children.Add(lb1); right.Children.Add(_incBinaries);

            _incWorlds = new FluentSwitch(true);
            var lb2 = Ui.Text("含世界存档", 11.5, Theme.TextSecondary);
            lb2.Margin = new Thickness(16, 0, 6, 0);
            right.Children.Add(lb2); right.Children.Add(_incWorlds);

            _btnCreate = new FluentButton("立即备份", Glyph.Save, true) { Height = 32, Margin = new Thickness(18, 0, 0, 0) };
            _btnCreate.Click += (s, e) => CreateBackup();
            right.Children.Add(_btnCreate);
            Grid.SetColumn(right, 1); head.Children.Add(right);
            Grid.SetRow(head, 0); root.Children.Add(head);

            // 进度条
            var prog = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            _bar = new ProgressBar
            {
                Height = 4, IsIndeterminate = true, Visibility = Visibility.Collapsed,
                Foreground = Theme.AccentBrush, Background = Theme.ControlFill, BorderThickness = new Thickness(0)
            };
            _progressText = Ui.Text("", 11, Theme.TextSecondary);
            _progressText.Margin = new Thickness(0, 4, 0, 0);
            prog.Children.Add(_bar); prog.Children.Add(_progressText);
            Grid.SetRow(prog, 1); root.Children.Add(prog);

            // 列表
            var card = Ui.Card(null, new Thickness(6));
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            scroll.Content = _list;
            card.Child = scroll;
            Grid.SetRow(card, 2); root.Children.Add(card);

            Content = root;
        }

        public void Reload()
        {
            _list.Children.Clear();
            if (App.Active == null)
            {
                _meta.Text = "未选择实例";
                _list.Children.Add(Hint("先在仪表盘导入一个服务器"));
                _btnCreate.IsEnabled = false;
                return;
            }
            _btnCreate.IsEnabled = !_busy;
            var all = BackupService.List();
            var mine = new List<BackupInfo>();
            foreach (var b in all)
                if (b.InstanceName == App.Active.Name || b.FileName.StartsWith(SafeName(App.Active.Name), StringComparison.OrdinalIgnoreCase))
                    mine.Add(b);

            _meta.Text = App.Active.Name + " · 共 " + mine.Count + " 个备份 · 存储于 " + BackupService.BackupRoot;

            if (mine.Count == 0)
            {
                _list.Children.Add(Hint("还没有备份。点右上角「立即备份」为当前实例打包一份。"));
                return;
            }
            foreach (var b in mine) _list.Children.Add(Row(b));
        }

        static string SafeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "instance";
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim();
        }

        Border Hint(string text)
        {
            var b = new Border { Padding = new Thickness(16, 28, 16, 28) };
            var t = Ui.Text(text, 12, Theme.TextTertiary);
            t.TextWrapping = TextWrapping.Wrap;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            b.Child = t;
            return b;
        }

        Border Row(BackupInfo b)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(7), Padding = new Thickness(12, 9, 10, 9),
                Margin = new Thickness(2, 1, 2, 1), Background = Brushes.Transparent
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ic = Ui.Icon(Glyph.Shield, 15, Theme.AccentBrush);
            Grid.SetColumn(ic, 0); g.Children.Add(ic);

            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Ui.Text(b.FileName, 12.3, Theme.TextPrimary));
            var sub = Ui.Text(b.SizeText + " · " + b.EntryCount + " 个文件 · " + b.Created.ToString("yyyy-MM-dd HH:mm"), 10.5, Theme.TextTertiary);
            sub.Margin = new Thickness(0, 2, 0, 0);
            sp.Children.Add(sub);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var restore = new FluentButton("还原", Glyph.Back, false, true) { Height = 26, Margin = new Thickness(0, 0, 6, 0) };
            restore.Click += (s, e) => Restore(b);
            var open = new FluentButton("打开", Glyph.Folder, false, true) { Height = 26, Margin = new Thickness(0, 0, 6, 0) };
            open.Click += (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + b.Path + "\""); } catch { } };
            var del = new FluentButton(null, Glyph.Delete, false, true) { Width = 30, Height = 26 };
            del.Click += (s, e) => Delete(b);
            btns.Children.Add(restore); btns.Children.Add(open); btns.Children.Add(del);
            Grid.SetColumn(btns, 2); g.Children.Add(btns);

            row.Child = g;
            row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Color.FromArgb(16, 255, 255, 255));
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            return row;
        }

        void CreateBackup()
        {
            if (App.Active == null || _busy) return;
            var inst = App.Active;
            _busy = true;
            _btnCreate.IsEnabled = false;
            _bar.Visibility = Visibility.Visible;
            _progressText.Text = "正在打包…";

            bool incBin = _incBinaries.IsOn;
            bool incWorld = _incWorlds.IsOn;

            Task.Factory.StartNew(() =>
            {
                string err;
                var path = BackupService.Create(inst, incBin, incWorld, (n, f) =>
                {
                    Dispatcher.BeginInvoke(new Action(() => { _progressText.Text = "已打包 " + n + " 个文件 · " + f; }));
                }, out err);
                return new object[] { path, err };
            }).ContinueWith(t =>
            {
                var r = t.Result;
                var path = r[0] as string;
                var err = r[1] as string;
                _busy = false;
                _bar.Visibility = Visibility.Collapsed;
                _progressText.Text = "";
                _btnCreate.IsEnabled = true;
                if (path != null)
                {
                    _win.Toast("备份完成：" + Path.GetFileName(path));
                }
                else
                {
                    _win.Toast("备份失败：" + err, false);
                }
                Reload();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Restore(BackupInfo b)
        {
            if (App.Active == null) return;
            if (App.IsRunning(App.Active.Id))
            {
                var r0 = MessageBox.Show(_win, "该实例正在运行。\n\n还原会覆盖文件，建议先停止服务器。\n\n要现在停止并还原吗？",
                    "实例运行中", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                if (r0 != MessageBoxResult.OK) return;
                App.StopInstance(App.Active.Id);
                System.Threading.Thread.Sleep(1200);
            }

            var r = MessageBox.Show(_win,
                "将把备份还原到：\n" + App.Active.Dir + "\n\n备份：" + b.FileName
                + "\n\n同名文件会被覆盖。建议先备份当前状态。\n\n继续吗？",
                "还原备份", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (r != MessageBoxResult.OK) return;

            _bar.Visibility = Visibility.Visible;
            _progressText.Text = "正在还原…";
            var target = App.Active.Dir;
            var zip = b.Path;
            Task.Factory.StartNew(() =>
            {
                string err;
                int n = BackupService.Restore(zip, target, true, out err);
                return new object[] { n, err };
            }).ContinueWith(t =>
            {
                var res = t.Result;
                int n = (int)res[0];
                var err = res[1] as string;
                _bar.Visibility = Visibility.Collapsed;
                _progressText.Text = "";
                if (err == null)
                {
                    App.RescanActive();
                    _win.Toast("已还原 " + n + " 个文件");
                    _win.RefreshAll();
                    Reload();
                }
                else _win.Toast("还原失败：" + err, false);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Delete(BackupInfo b)
        {
            if (App.Conf.ConfirmDestructive &&
                MessageBox.Show(_win, "删除备份「" + b.FileName + "」？\n\n此操作不可撤销。", "删除备份",
                    MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            BackupService.Delete(b.Path);
            _win.Toast("已删除备份");
            Reload();
        }
    }
}
