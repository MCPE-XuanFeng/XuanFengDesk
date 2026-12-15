using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace XuanFengDesk
{
    /// <summary>Fluent 图标（Segoe Fluent Icons / Segoe MDL2 Assets 字形）。</summary>
    public static class Glyph
    {
        public const string Home = "\uE80F";
        public const string Console = "\uE756";
        public const string Folder = "\uE8B7";
        public const string Settings = "\uE713";
        public const string Play = "\uE768";
        public const string Stop = "\uE71A";
        public const string Restart = "\uE72C";
        public const string Add = "\uE710";
        public const string Delete = "\uE74D";
        public const string Copy = "\uE8C8";
        public const string Save = "\uE74E";
        public const string Back = "\uE72B";
        public const string Up = "\uE74A";
        public const string Refresh = "\uE72C";
        public const string Warning = "\uE7BA";
        public const string Check = "\uE73E";
        public const string Info = "\uE946";
        public const string Plugin = "\uE8F1";
        public const string Globe = "\uE774";
        public const string Chip = "\uE950";
        public const string Chevron = "\uE76C";
        public const string Close = "\uE8BB";
        public const string Minimize = "\uE921";
        public const string Maximize = "\uE922";
        public const string Restore = "\uE923";
        public const string Edit = "\uE70F";
        public const string Terminal = "\uE756";
        public const string Shield = "\uEA18";
        public const string Power = "\uE7E8";
        public const string Search = "\uE721";
        public const string Download = "\uE896";
        public const string Document = "\uE8A5";
        public const string Clock = "\uE823";
        public const string People = "\uE716";
    }

    public static class Ui
    {
        public const double Radius = 8;
        public const double RadiusCard = 10;

        public static TextBlock Text(string s, double size = 13, Brush fg = null, FontWeight? w = null)
        {
            return new TextBlock
            {
                Text = s,
                FontSize = size,
                Foreground = fg ?? Theme.TextPrimary,
                FontFamily = Theme.FontFamily,
                FontWeight = w ?? FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static TextBlock Icon(string glyph, double size = 16, Brush fg = null)
        {
            return new TextBlock
            {
                Text = glyph,
                FontSize = size,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                Foreground = fg ?? Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
        }

        public static Border Card(UIElement child, Thickness? pad = null, double radius = RadiusCard)
        {
            return new Border
            {
                Background = Theme.CardFill,
                BorderBrush = Theme.StrokeSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(radius),
                Padding = pad ?? new Thickness(16),
                Child = child,
                Effect = Theme.Shadow(10, 0.10, 2)
            };
        }

        public static Border Separator(bool horizontal = true)
        {
            return new Border
            {
                Background = Theme.Separator,
                Height = horizontal ? 1 : double.NaN,
                Width = horizontal ? double.NaN : 1,
                Margin = horizontal ? new Thickness(0, 6, 0, 6) : new Thickness(6, 0, 6, 0)
            };
        }

        public static StackPanel Stack(Orientation o = Orientation.Vertical, double gap = 0)
        {
            var p = new StackPanel { Orientation = o };
            if (gap > 0) p.Margin = new Thickness(0);
            return p;
        }

        public static void Gap(StackPanel p, double v) { }
    }

    /// <summary>带 Fluent 悬停/按下状态（颜色插值动画）的按钮。</summary>
    public class FluentButton : Button
    {
        public bool IsPrimary;
        public bool IsSubtle;
        public string GlyphText;

        readonly Border _bg = new Border();
        readonly TextBlock _icon;
        readonly TextBlock _label;

        public FluentButton(string label, string glyph = null, bool primary = false, bool subtle = false)
        {
            IsPrimary = primary;
            IsSubtle = subtle;
            GlyphText = glyph;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            Focusable = true;
            Background = Brushes.Transparent;
            BorderThickness = new Thickness(0);
            Padding = new Thickness(0);
            Template = BuildTemplate();

            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (glyph != null)
            {
                _icon = Ui.Icon(glyph, 15, primary ? Brushes.White : Theme.TextPrimary);
                _icon.Margin = new Thickness(0, 0, label == null ? 0 : 8, 0);
                sp.Children.Add(_icon);
            }
            if (label != null)
            {
                _label = Ui.Text(label, 13, primary ? Brushes.White : Theme.TextPrimary, FontWeights.SemiBold);
                sp.Children.Add(_label);
            }
            _content = sp;
            Height = 34;
            MinWidth = label == null ? 34 : 0;
            base.Content = sp;

            MouseEnter += (s, e) => AnimateBg(HoverBrush());
            MouseLeave += (s, e) => AnimateBg(RestBrush());
            PreviewMouseLeftButtonDown += (s, e) => AnimateBg(PressBrush());
            PreviewMouseLeftButtonUp += (s, e) => AnimateBg(IsMouseOver ? HoverBrush() : RestBrush());
        }

        object _content;

        Brush RestBrush()
        {
            if (IsPrimary) return Theme.AccentBrush;
            if (IsSubtle) return Brushes.Transparent;
            return Theme.ControlFill;
        }
        Brush HoverBrush()
        {
            if (IsPrimary) return new SolidColorBrush(Lighten(Theme.Accent, 0.12));
            if (IsSubtle) return new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
            return new SolidColorBrush(Lighten(Theme.C(2), 0.10));
        }
        Brush PressBrush()
        {
            if (IsPrimary) return new SolidColorBrush(Darken(Theme.Accent, 0.10));
            if (IsSubtle) return new SolidColorBrush(Color.FromArgb(44, 255, 255, 255));
            return new SolidColorBrush(Darken(Theme.C(2), 0.06));
        }

        static Color Lighten(Color c, double f)
        {
            return Color.FromRgb((byte)Math.Min(255, c.R + (255 - c.R) * f), (byte)Math.Min(255, c.G + (255 - c.G) * f), (byte)Math.Min(255, c.B + (255 - c.B) * f));
        }
        static Color Darken(Color c, double f)
        {
            return Color.FromRgb((byte)(c.R * (1 - f)), (byte)(c.G * (1 - f)), (byte)(c.B * (1 - f)));
        }

        void AnimateBg(Brush target)
        {
            var from = _bg.Background as SolidColorBrush ?? new SolidColorBrush(Colors.Transparent);
            var to = target as SolidColorBrush;
            if (to == null) { _bg.Background = target; return; }
            var anim = new ColorAnimation(to.Color, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            var nb = new SolidColorBrush(from.Color);
            nb.BeginAnimation(SolidColorBrush.ColorProperty, anim);
            _bg.Background = nb;
        }

        ControlTemplate BuildTemplate()
        {
            var t = new ControlTemplate(typeof(FluentButton));
            var root = new FrameworkElementFactory(typeof(Grid));
            var bgf = new FrameworkElementFactory(typeof(Border), "bg");
            bgf.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bgf.SetValue(Border.SnapsToDevicePixelsProperty, true);
            bgf.SetValue(Border.BackgroundProperty, IsPrimary ? (Brush)Theme.AccentBrush : IsSubtle ? Brushes.Transparent : (Brush)Theme.ControlFill);
            bgf.SetValue(Border.BorderThicknessProperty, IsSubtle ? new Thickness(0) : new Thickness(1));
            bgf.SetValue(Border.BorderBrushProperty, IsPrimary ? Brushes.Transparent : Theme.StrokeSoft);
            root.AppendChild(bgf);

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.MarginProperty, new Thickness(12, 0, 12, 0));
            root.AppendChild(cp);

            t.VisualTree = root;
            Loaded += (s, e) =>
            {
                var el = t.FindName("bg", this) as Border;
                if (el != null) { _bg.Background = el.Background; }
            };
            return t;
        }

        protected override void OnRender(DrawingContext dc) { base.OnRender(dc); }
    }

    /// <summary>Fluent 导航项（左侧 NavigationView）。</summary>
    public class FluentNavItem : Border
    {
        readonly Border _pill;
        readonly Border _indicator;
        readonly TextBlock _icon;
        readonly TextBlock _label;
        public string Key;
        public event Action<string> Clicked;

        bool _selected;
        public bool Selected
        {
            get { return _selected; }
            set
            {
                _selected = value;
                Animate(value ? Theme.AccentSoft : Brushes.Transparent);
                _indicator.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                _icon.Foreground = value ? Theme.AccentBrush : Theme.TextSecondary;
                _label.Foreground = value ? Theme.TextPrimary : Theme.TextSecondary;
                _label.FontWeight = value ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        public FluentNavItem(string key, string glyph, string label)
        {
            Key = key;
            Height = 42;
            Margin = new Thickness(4, 1, 4, 1);
            Cursor = Cursors.Hand;
            Background = Brushes.Transparent;
            CornerRadius = new CornerRadius(6);

            _pill = new Border { CornerRadius = new CornerRadius(6), Background = Brushes.Transparent };

            var content = new Grid { Margin = new Thickness(12, 0, 10, 0) };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            content.ColumnDefinitions.Add(new ColumnDefinition());
            _icon = Ui.Icon(glyph, 16, Theme.TextSecondary);
            _icon.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(_icon, 0); content.Children.Add(_icon);
            _label = Ui.Text(label, 13, Theme.TextSecondary);
            Grid.SetColumn(_label, 1); content.Children.Add(_label);

            _indicator = new Border
            {
                Width = 3, Height = 16, CornerRadius = new CornerRadius(2),
                Background = Theme.AccentBrush, HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(-1, 0, 0, 0), Visibility = Visibility.Collapsed
            };

            var wrap = new Grid();
            wrap.Children.Add(_pill);
            wrap.Children.Add(content);
            wrap.Children.Add(_indicator);
            Child = wrap;

            MouseEnter += (s, e) => { if (!Selected) Animate(new SolidColorBrush(Color.FromArgb(20, 255, 255, 255))); };
            MouseLeave += (s, e) => { if (!Selected) Animate(Brushes.Transparent); };
            MouseLeftButtonUp += (s, e) => { var h = Clicked; if (h != null) h(Key); };
        }

        void Animate(Brush target)
        {
            var to = target as SolidColorBrush;
            var from = _pill.Background as SolidColorBrush ?? new SolidColorBrush(Colors.Transparent);
            if (to == null) { _pill.Background = target; return; }
            var nb = new SolidColorBrush(from.Color);
            nb.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(to.Color, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _pill.Background = nb;
        }
    }

    /// <summary>Fluent 开关（ToggleSwitch），带滑动动画。</summary>
    public class FluentSwitch : Border
    {
        readonly Border _track;
        readonly Ellipse _knob;
        bool _on;
        public event Action<bool> Toggled;
        public bool IsOn
        {
            get { return _on; }
            set { if (_on == value) return; _on = value; Apply(true); }
        }

        public FluentSwitch(bool on = false)
        {
            _on = on;
            Width = 40; Height = 20; Cursor = Cursors.Hand;
            _track = new Border { CornerRadius = new CornerRadius(10) };
            var g = new Grid();
            g.Children.Add(_track);
            _knob = new Ellipse { Width = 12, Height = 12, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 0, 0, 0) };
            g.Children.Add(_knob);
            Child = g;
            Apply(false);
            MouseLeftButtonUp += (s, e) => { _on = !_on; Apply(true); var h = Toggled; if (h != null) h(_on); };
        }

        void Apply(bool animate)
        {
            _track.Background = _on ? Theme.AccentBrush : (Brush)new SolidColorBrush(Color.FromArgb(0x66, 0x8A, 0x8A, 0x8A));
            double left = _on ? 22 : 4;
            if (animate)
            {
                var th = new ThicknessAnimation(new Thickness(left, 0, 0, 0), TimeSpan.FromMilliseconds(160))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                _knob.BeginAnimation(MarginProperty, th);
            }
            else _knob.Margin = new Thickness(left, 0, 0, 0);
        }
    }

    /// <summary>侧边栏式条目（设置页用）：标题 + 描述 + 右侧控件。</summary>
    public static class Rows
    {
        public static Grid Setting(string title, string desc, UIElement right)
        {
            var g = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(Ui.Text(title, 13, Theme.TextPrimary, FontWeights.SemiBold));
            if (!string.IsNullOrEmpty(desc))
            {
                var d = Ui.Text(desc, 11.5, Theme.TextSecondary);
                d.TextWrapping = TextWrapping.Wrap;
                d.Margin = new Thickness(0, 3, 0, 0);
                left.Children.Add(d);
            }
            Grid.SetColumn(left, 0); g.Children.Add(left);
            if (right != null)
            {
                var fe = right as FrameworkElement;
                if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(right, 1); g.Children.Add(right);
            }
            return g;
        }
    }
}
