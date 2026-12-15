using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace XuanFengDesk
{
    /// <summary>
    /// 主题热切换：遍历可视树就地换色，不重建窗口。
    ///
    /// v1.1 的做法是"关掉旧窗口、开一个新窗口"，代价是：
    ///   · 当前页面、滚动位置、控制台内容全部丢
    ///   · 若正在运行服务端，虽然进程不受影响，但界面会闪一下
    /// 这里改为按控件类型重新刷色，保留全部界面状态。
    ///
    /// 关键点：Theme 的静态画刷属性是 get-only 且每次返回新实例，
    /// 因此不能只替换引用，必须按「这个控件当前是什么颜色」反查它的语义角色。
    /// 做法是先把旧色板、新色板的颜色收集成集合，再做映射替换。
    /// </summary>
    public static class ThemeSwitcher
    {
        /// <summary>切换主题并就地刷新整窗，返回被实际改色的控件数量。</summary>
        public static int Apply(Window win, bool dark)
        {
            if (win == null) return 0;
            var oldDark = Theme.IsDark;
            Theme.IsDark = dark;

            // 收集旧/新色板，建立映射
            var map = BuildColorMap(oldDark, dark);
            if (map.Count == 0) return 0;

            if (win is MainWindow) ((MainWindow)win).RefreshBackdrop();
            int changed = Walk(win, map);
            RefreshDocumentColors(win, dark);
            return changed;
        }

        static Dictionary<Color, Color> BuildColorMap(bool oldDark, bool newDark)
        {
            var map = new Dictionary<Color, Color>();
            Theme.IsDark = oldDark;
            var oldPalette = Snapshot();
            Theme.IsDark = newDark;
            var newPalette = Snapshot();

            for (int i = 0; i < oldPalette.Count && i < newPalette.Count; i++)
            {
                var o = oldPalette[i];
                var n = newPalette[i];
                if (o != n && !map.ContainsKey(o)) map[o] = n;
            }
            return map;
        }

        /// <summary>取一份当前（Theme.IsDark 决定）的关键颜色快照。</summary>
        static List<Color> Snapshot()
        {
            var list = new List<Color>();
            // 顺序必须与 BuildColorMap 的配对一致：两个快照用同一函数生成
            list.Add(Theme.C(0));   // window base
            list.Add(Theme.C(1));   // card
            list.Add(Theme.C(2));   // control
            list.Add(Theme.C(3));   // stroke
            list.Add(Theme.C(4));   // layer
            list.Add(Theme.C(5));   // text primary
            list.Add(Theme.C(6));   // text secondary
            list.Add(Theme.C(7));   // text tertiary
            list.Add(Theme.C(8));   // titlebar
            list.Add(Theme.C(9));   // separator
            return list;
        }

        static int Walk(DependencyObject root, Dictionary<Color, Color> map)
        {
            if (root == null) return 0;
            int changed = TryRepaint(root, map);

            // 可视树（渲染后才有子节点）
            int vn = 0;
            try { vn = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < vn; i++)
            {
                DependencyObject child = null;
                try { child = VisualTreeHelper.GetChild(root, i); } catch { }
                if (child != null && !ReferenceEquals(child, root)) changed += Walk(child, map);
            }

            // 逻辑树：窗口未 Show 时可视树为空，必须靠它遍历；
            // 已渲染的控件会同时出现在两棵树里，因此用 HashSet 去重由外层 FindAll 负责，
            // 这里只做"有可视子树就不走逻辑树"的剪枝，避免重复计数。
            if (vn == 0)
            {
                var fe = root as FrameworkElement;
                if (fe != null)
                {
                    foreach (var c in LogicalTreeHelper.GetChildren(fe))
                    {
                        var dep = c as DependencyObject;
                        if (dep != null) changed += Walk(dep, map);
                    }
                }
                else
                {
                    var ce = root as ContentElement;
                    if (ce != null)
                    {
                        foreach (var c in LogicalTreeHelper.GetChildren(ce))
                        {
                            var dep = c as DependencyObject;
                            if (dep != null) changed += Walk(dep, map);
                        }
                    }
                }
            }
            return changed;
        }

        static int TryRepaint(DependencyObject d, Dictionary<Color, Color> map)
        {
            int n = 0;
            // Border / Panel / Control 的 Background
            var ctl = d as Control;
            if (ctl != null)
            {
                if (RepaintBrush(ctl, Control.BackgroundProperty, map)) n++;
                if (RepaintBrush(ctl, Control.ForegroundProperty, map)) n++;
                if (RepaintBrush(ctl, Control.BorderBrushProperty, map)) n++;
            }

            var border = d as Border;
            if (border != null)
            {
                if (RepaintBrush(border, Border.BackgroundProperty, map)) n++;
                if (RepaintBrush(border, Border.BorderBrushProperty, map)) n++;
            }

            var panel = d as Panel;
            if (panel != null && RepaintBrush(panel, Panel.BackgroundProperty, map)) n++;

            var tb = d as TextBlock;
            if (tb != null && RepaintBrush(tb, TextBlock.ForegroundProperty, map)) n++;

            var shape = d as System.Windows.Shapes.Shape;
            if (shape != null)
            {
                if (RepaintBrush(shape, System.Windows.Shapes.Shape.FillProperty, map)) n++;
                if (RepaintBrush(shape, System.Windows.Shapes.Shape.StrokeProperty, map)) n++;
            }
            return n;
        }

        static bool RepaintBrush(DependencyObject d, DependencyProperty prop, Dictionary<Color, Color> map)
        {
            try
            {
                var sb = d.GetValue(prop) as SolidColorBrush;
                if (sb == null) return false;
                Color nc;
                if (!map.TryGetValue(sb.Color, out nc)) return false;
                // 已冻结的画刷不能改，直接换新实例
                d.SetValue(prop, new SolidColorBrush(nc));
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// 控制台用 RichTextBox，正文颜色写死在每个 Run 上，需要单独刷新。
        /// 深色底固定不变（终端习惯），只调整正文/时间戳的可读性。
        /// </summary>
        static void RefreshDocumentColors(Window win, bool dark)
        {
            foreach (var rtb in FindAll<RichTextBox>(win))
            {
                try
                {
                    var fg = dark
                        ? new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6))
                        : new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6));
                    // 控制台始终深底，正文保持浅色
                    rtb.Foreground = fg;
                }
                catch { }
            }
        }

        public static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
        {
            var result = new List<T>();
            var seen = new HashSet<DependencyObject>();
            var stack = new Stack<DependencyObject>();
            if (root != null) stack.Push(root);
            int guard = 0;
            while (stack.Count > 0 && guard++ < 50000)
            {
                var d = stack.Pop();
                if (d == null || !seen.Add(d)) continue;

                var t = d as T;
                if (t != null) result.Add(t);

                // 可视树优先（渲染后才有）
                int n = 0;
                try { n = VisualTreeHelper.GetChildrenCount(d); } catch { }
                for (int i = 0; i < n; i++)
                {
                    DependencyObject c = null;
                    try { c = VisualTreeHelper.GetChild(d, i); } catch { }
                    if (c != null) stack.Push(c);
                }

                // 逻辑树兜底：窗口未 Show 时可视树为空，只能靠逻辑树遍历
                var fe = d as FrameworkElement;
                if (fe != null)
                {
                    foreach (var child in LogicalTreeHelper.GetChildren(fe))
                    {
                        var cd = child as DependencyObject;
                        if (cd != null) stack.Push(cd);
                    }
                }
                else
                {
                    var ce = d as ContentElement;
                    if (ce != null)
                    {
                        foreach (var child in LogicalTreeHelper.GetChildren(ce))
                        {
                            var cd = child as DependencyObject;
                            if (cd != null) stack.Push(cd);
                        }
                    }
                }
            }
            return result;
        }
    }
}
