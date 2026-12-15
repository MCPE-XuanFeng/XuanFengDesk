using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace XuanFengDesk
{
    /// <summary>文件夹选择：用内置 WinForms FolderBrowser（无需 WPF 的 Vista 对话框包装）。</summary>
    public static class PathPicker
    {
        public static string PickFolder(string description)
        {
            try
            {
                var dlg = new System.Windows.Forms.FolderBrowserDialog
                {
                    Description = description,
                    ShowNewFolderButton = false,
                    RootFolder = Environment.SpecialFolder.MyComputer
                };
                var r = dlg.ShowDialog();
                if (r == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                    return dlg.SelectedPath;
            }
            catch { }
            return null;
        }

        public static string PickFile(string filter, string title = "选择文件")
        {
            try
            {
                var dlg = new System.Windows.Forms.OpenFileDialog { Filter = filter, Title = title, CheckFileExists = true };
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) return dlg.FileName;
            }
            catch { }
            return null;
        }
    }

    /// <summary>Fluent 风格的文本输入对话框。</summary>
    public static class TextPrompt
    {
        public static string Ask(string title, string label, string initial = "")
        {
            string result = null;
            var w = new Window
            {
                Title = title, Width = 420, Height = 210, WindowStyle = WindowStyle.None,
                AllowsTransparency = true, Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Application.Current.MainWindow, FontFamily = Theme.FontFamily,
                ResizeMode = ResizeMode.NoResize
            };
            var card = Ui.Card(null, new Thickness(20));
            card.CornerRadius = new CornerRadius(12);
            card.Effect = Theme.Shadow(28, 0.38, 4);
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 16, Theme.TextPrimary, FontWeights.SemiBold));
            var lb = Ui.Text(label, 11.5, Theme.TextSecondary);
            lb.Margin = new Thickness(0, 6, 0, 10);
            sp.Children.Add(lb);

            var box = new TextBox
            {
                Text = initial, Height = 34, FontSize = 13, Foreground = Theme.TextPrimary,
                Background = Theme.ControlFill, BorderThickness = new Thickness(1),
                BorderBrush = Theme.Stroke, Padding = new Thickness(10, 0, 10, 0),
                VerticalContentAlignment = VerticalAlignment.Center, CaretBrush = Theme.TextPrimary,
                FontFamily = Theme.FontFamily
            };
            sp.Children.Add(box);

            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = new FluentButton("确定", null, true) { Width = 84 };
            ok.Click += (s, e) => { result = box.Text; w.Close(); };
            var cancel = new FluentButton("取消", null, false, true) { Width = 84, Margin = new Thickness(8, 0, 0, 0) };
            cancel.Click += (s, e) => { w.Close(); };
            bar.Children.Add(ok); bar.Children.Add(cancel);
            sp.Children.Add(bar);

            card.Child = sp;
            w.Content = card;
            w.Loaded += (s, e) => { box.Focus(); box.SelectAll(); };
            box.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) { result = box.Text; w.Close(); } else if (e.Key == System.Windows.Input.Key.Escape) w.Close(); };
            w.ShowDialog();
            return result;
        }
    }
}
