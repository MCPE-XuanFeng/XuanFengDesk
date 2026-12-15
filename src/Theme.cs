using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace XuanFengDesk
{
    /// <summary>
    /// Fluent Design 设计令牌：颜色、圆角、阴影、字体。
    /// 参照 WinUI 3 Fluent 2 的 Light/Dark 双主题色阶。
    /// </summary>
    public static class Theme
    {
        /// <summary>应用版本（唯一来源，界面各处统一引用）。</summary>
        public const string AppVersion = "1.2.0";
        public const string AppName = "玄风桌面版";

        public static bool IsDark = true;
        public static Color Accent = Color.FromRgb(0x4C, 0x8B, 0xF5);

        // ---- 深色（Mica Dark）----
        static readonly Color[] Dark = {
            Color.FromRgb(0x20, 0x20, 0x20), // 0 window base
            Color.FromRgb(0x2B, 0x2B, 0x2B), // 1 card
            Color.FromRgb(0x32, 0x32, 0x32), // 2 card hover / control
            Color.FromRgb(0x3A, 0x3A, 0x3A), // 3 stroke / control rest
            Color.FromRgb(0x1A, 0x1A, 0x1A), // 4 layer deep (console)
            Color.FromRgb(0xF2, 0xF2, 0xF2), // 5 text primary
            Color.FromRgb(0xB4, 0xB4, 0xB4), // 6 text secondary
            Color.FromRgb(0x86, 0x86, 0x86), // 7 text tertiary
            Color.FromRgb(0x10, 0x10, 0x10), // 8 titlebar
            Color.FromRgb(0x2E, 0x2E, 0x2E)  // 9 separator
        };

        // ---- 浅色（Mica Light）----
        static readonly Color[] Light = {
            Color.FromRgb(0xF3, 0xF3, 0xF3),
            Color.FromRgb(0xFF, 0xFF, 0xFF),
            Color.FromRgb(0xF6, 0xF6, 0xF6),
            Color.FromRgb(0xE1, 0xE1, 0xE1),
            Color.FromRgb(0xFA, 0xFA, 0xFA),
            Color.FromRgb(0x1A, 0x1A, 0x1A),
            Color.FromRgb(0x5C, 0x5C, 0x5C),
            Color.FromRgb(0x8A, 0x8A, 0x8A),
            Color.FromRgb(0xF0, 0xF0, 0xF0),
            Color.FromRgb(0xE5, 0xE5, 0xE5)
        };

        public static Color C(int i) { return (IsDark ? Dark : Light)[i]; }

        public static SolidColorBrush CardFill { get { return Freeze(new SolidColorBrush(C(1))); } }
        public static SolidColorBrush WindowFill { get { return Freeze(new SolidColorBrush(C(0))); } }
        public static SolidColorBrush Stroke { get { return Freeze(new SolidColorBrush(C(3))); } }
        public static SolidColorBrush StrokeSoft { get { return Freeze(new SolidColorBrush(Color.FromArgb(38, 255, 255, 255))); } }
        public static SolidColorBrush TextPrimary { get { return Freeze(new SolidColorBrush(C(5))); } }
        public static SolidColorBrush TextSecondary { get { return Freeze(new SolidColorBrush(C(6))); } }
        public static SolidColorBrush TextTertiary { get { return Freeze(new SolidColorBrush(C(7))); } }
        public static SolidColorBrush AccentBrush { get { return Freeze(new SolidColorBrush(Accent)); } }
        public static SolidColorBrush AccentSoft { get { return Freeze(new SolidColorBrush(Color.FromArgb(0x38, Accent.R, Accent.G, Accent.B))); } }
        public static SolidColorBrush ControlFill { get { return Freeze(new SolidColorBrush(C(2))); } }
        public static SolidColorBrush Layer { get { return Freeze(new SolidColorBrush(C(4))); } }
        public static SolidColorBrush Separator { get { return Freeze(new SolidColorBrush(C(9))); } }

        public static SolidColorBrush Success { get { return Freeze(new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0x6A))); } }
        public static SolidColorBrush Warning { get { return Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0xB0, 0x3C))); } }
        public static SolidColorBrush Danger { get { return Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0x5D, 0x5D))); } }

        public static SolidColorBrush Freeze(SolidColorBrush b) { if (b.CanFreeze) b.Freeze(); return b; }

        public static FontFamily FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
        public static FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas, Lucida Console");

        public static DropShadowEffect Shadow(double blur, double opacity, double depth)
        {
            var e = new DropShadowEffect {
                Color = Color.FromRgb(0, 0, 0), BlurRadius = blur,
                ShadowDepth = depth, Opacity = opacity, Direction = 270, RenderingBias = RenderingBias.Performance
            };
            e.Freeze();
            return e;
        }

        /// <summary>Mica 基底：多层径向渐变模拟 Fluent 背景材质。</summary>
        public static Brush MicaBackground()
        {
            var g = new DrawingGroup();
            var a = Accent;
            var baseColor = IsDark ? Color.FromRgb(0x1B, 0x1C, 0x1F) : Color.FromRgb(0xF6, 0xF7, 0xFA);
            g.Children.Add(new GeometryDrawing(
                new LinearGradientBrush(IsDark ? Color.FromRgb(0x16, 0x17, 0x1A) : Color.FromRgb(0xEC, 0xEE, 0xF4),
                    baseColor, 45), null, new RectangleGeometry(new Rect(0, 0, 1000, 1000))));
            g.Children.Add(new GeometryDrawing(
                new RadialGradientBrush(Color.FromArgb(IsDark ? (byte)0x34 : (byte)0x1E, a.R, a.G, a.B), Colors.Transparent),
                null, new RectangleGeometry(new Rect(-260, -220, 900, 640))));
            g.Children.Add(new GeometryDrawing(
                new RadialGradientBrush(Color.FromArgb(IsDark ? (byte)0x22 : (byte)0x12, 0x7C, 0x5C, 0xC8), Colors.Transparent),
                null, new RectangleGeometry(new Rect(420, 320, 820, 640))));
            g.Freeze();
            var b = new DrawingBrush(g) { Stretch = Stretch.Fill, TileMode = TileMode.None };
            b.Freeze();
            return b;
        }
    }
}
