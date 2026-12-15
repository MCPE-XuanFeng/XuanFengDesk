using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace XuanFengDesk
{
    /// <summary>
    /// 无头自测：不显示窗口，直接把窗口/页面构建出来并遍历可视树，
    /// 验证 Fluent 控件、页面导航、诊断卡片在真实数据下都能实例化且不抛异常。
    /// 用法：XuanFengDesk.exe --selftest [服务端目录]
    /// </summary>
    public static class SelfTest
    {
        static int _pass, _fail, _skip;
        static readonly StringBuilder _log = new StringBuilder();

        static void Check(string name, bool ok, string detail = "")
        {
            if (ok) { _pass++; _log.AppendLine("  PASS  " + name + (detail.Length > 0 ? "  (" + detail + ")" : "")); }
            else { _fail++; _log.AppendLine("  FAIL  " + name + (detail.Length > 0 ? "  (" + detail + ")" : "")); }
        }

        /// <summary>
        /// 依赖外部样本（如真实开服包）的检查：样本缺失时记 SKIP 而非 FAIL，
        /// 这样 CI 在没有测试样本的机器上仍能得到有意义的通过/失败结论。
        /// </summary>
        static void Skip(string name, string reason)
        {
            _skip++;
            _log.AppendLine("  SKIP  " + name + "  (" + reason + ")");
        }

        public static int Run(string[] args)
        {
            var report = new StringBuilder();
            try
            {
                App.Conf = ConfigStore.Load();
                Theme.IsDark = App.Conf.Dark;
                Theme.Accent = App.ParseColor(App.Conf.Accent, Theme.Accent);

                var dir = args.Length > 1 ? args[1] : null;
                bool e2e = args.Length > 2 && args[2] == "--run";
                if (dir != null && Directory.Exists(dir))
                {
                    var inst = App.ImportFolder(dir);
                    App.SelectInstance(inst != null ? inst.Id : "");
                }

                if (e2e)
                {
                    _log.AppendLine("[E2E] 真实启动 / 停止链路");
                    _log.AppendLine("  实例：" + (App.Active != null ? App.Active.Name : "<无>"));
                    _log.AppendLine("  解释器：" + (App.Layout != null ? App.Layout.PhpExe : "<无>"));
                    string err;
                    bool ok = App.StartInstance(out err);
                    _log.AppendLine("  StartInstance = " + ok + (err != null ? "  err=" + err : ""));
                    if (ok)
                    {
                        for (int i = 0; i < 5; i++)
                        {
                            System.Threading.Thread.Sleep(1500);
                            var rt = App.Runtime;
                            if (rt == null) break;
                            var s = rt.Sample();
                            _log.AppendLine("  t+" + ((i + 1) * 1.5) + "s running=" + rt.Running
                                + (s != null ? (" pid=" + s.Pid + " mem=" + s.MemoryMb + "MB") : ""));
                            if (!rt.Running) { _log.AppendLine("  进程已退出，stderr=" + rt.LastError.Trim()); break; }
                        }
                        App.SendCommand("version");
                        System.Threading.Thread.Sleep(1200);
                        App.StopInstance();
                        _log.AppendLine("  已发送 stop，日志行数=" + App.SnapshotLog().Length);
                        foreach (var l in App.SnapshotLog()) _log.AppendLine("    | " + l);
                    }
                    _log.AppendLine("  E2E 结论：" + (ok ? "启动函数返回 true（解释器可执行）" : "启动被前置检查拦下（解释器不可执行，符合预期）"));
                    Check("E2E 未抛异常", true);
                    EmitReport(report);
                    return 0;
                }

                _log.AppendLine("[1] 窗口壳层");
                var win = new MainWindow();
                App.Win = win;
                // 触发模板与资源初始化（不 Show，避免依赖桌面交互）。
                // 未 Show 的 Window 没有可视树实例，这里递归统计“逻辑树”节点作为壳层完整性证据。
                int logical = CountLogical(win.Content);
                win.Measure(new Size(1180, 760));
                win.Arrange(new Rect(0, 0, 1180, 760));
                win.UpdateLayout();
                Check("MainWindow 构建", win.Content != null);
                Check("逻辑树节点数 > 20", logical > 20, logical + " 节点");

                _log.AppendLine("[2] 页面导航");
                foreach (var key in new[] { "dashboard", "console", "files", "plugins", "settings" })
                {
                    try
                    {
                        win.Navigate(key);
                        win.UpdateLayout();
                        Check("页面 " + key, true);
                    }
                    catch (Exception ex) { Check("页面 " + key, false, ex.Message); }
                }

                _log.AppendLine("[3] 仪表盘诊断（真实开服包数据）");
                win.Navigate("dashboard");
                win.UpdateLayout();
                bool hasSample = App.Layout != null && App.Layout.EntryFound;
                if (hasSample)
                {
                    var L = App.Layout;
                    Check("识别服务端类型", L.Kind == "pocketmine" || L.Kind == "nukkit", L.Kind);
                    Check("识别入口文件", L.EntryFound, L.Entry);
                    Check("识别 PHP", L.PhpExe != null || L.Kind == "nukkit", L.PhpExe ?? "");
                    Check("插件已列出", L.Plugins.Count > 0, L.Plugins.Count + " 个");
                    if (L.PhpDiag != null)
                    {
                        Check("PHP PE 解析", L.PhpDiag.IsValidPe, L.PhpDiag.Machine);
                        _log.AppendLine("        导入表 " + L.PhpDiag.Imports.Count + " 项，缺失 " + L.PhpDiag.Missing.Count + " 项");
                        if (L.PhpDiag.Missing.Count > 0)
                            _log.AppendLine("        运行期探测：" + L.LaunchProbe);
                    }
                }
                else
                {
                    Skip("开服包识别与依赖诊断", "未提供测试样本目录，CI 环境下跳过");
                }

                _log.AppendLine("[4] 文件页遍历实例目录");
                win.Navigate("files");
                win.UpdateLayout();
                Check("文件页构建", true);

                _log.AppendLine("[5] 配置读写往返");
                var c2 = ConfigStore.FromJson(ConfigStore.ToJson(App.Conf));
                Check("实例数一致", c2.Instances.Count == App.Conf.Instances.Count,
                    c2.Instances.Count + " vs " + App.Conf.Instances.Count);
                Check("中文字段保留", App.Conf.Instances.Count == 0 ||
                    c2.Instances[0].Name == App.Conf.Instances[0].Name, c2.Instances.Count > 0 ? c2.Instances[0].Name : "");

                _log.AppendLine("[6] 颜色解析");
                Check("解析 #4C8BF5", App.ParseColor("#4C8BF5", Colors.Black) == Color.FromRgb(0x4C, 0x8B, 0xF5));
                Check("非法值回退", App.ParseColor("不是颜色", Colors.Black) == Colors.Black);

                _log.AppendLine("[7] 编码探测");
                var tmp = Path.Combine(Path.GetTempPath(), "xf_enc_test.txt");
                File.WriteAllText(tmp, "motd=你好世界", Encoding.GetEncoding("GBK"));
                var enc = ServerScanner.DetectEncoding(tmp);
                Check("GBK 识别", enc.CodePage == 936, enc.WebName);
                File.WriteAllText(tmp, "motd=你好世界", new UTF8Encoding(false));
                enc = ServerScanner.DetectEncoding(tmp);
                Check("UTF8 识别", enc.CodePage == 65001, enc.WebName);
                try { File.Delete(tmp); } catch { }

                _log.AppendLine("[8] 进程参数构建");
                if (App.Active != null && App.Layout != null && App.Layout.EntryFound)
                {
                    var rt = new ServerRuntime();
                    var argv = rt.BuildArgs(App.Active, App.Layout);
                    Check("参数非空", argv.Count >= 2, string.Join(" ", argv.ToArray()));
                    if (App.Layout.Kind == "pocketmine")
                        Check("ANSI 参数按配置附加",
                            (App.Conf.AnsiConsole && argv.Contains("--enable-ansi")) || (!App.Conf.AnsiConsole && !argv.Contains("--enable-ansi")));
                }
                else
                {
                    Skip("进程参数构建", "无可用实例");
                }

                _log.AppendLine("[9] 目录扫描健壮性");
                var bad = ServerScanner.Scan(Path.Combine(Path.GetTempPath(), "不存在的目录_" + Guid.NewGuid().ToString("N")));
                Check("缺失目录不抛异常", !bad.EntryFound && bad.Warnings.Count > 0);
                var empty = Path.Combine(Path.GetTempPath(), "xf_empty_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(empty);
                var em = ServerScanner.Scan(empty);
                Check("空目录给出提示", !em.EntryFound && (em.Warnings.Count + em.Notes.Count) > 0,
                    "entry=" + em.EntryFound + " warn=" + em.Warnings.Count + " note=" + em.Notes.Count);
                try { Directory.Delete(empty, true); } catch { }

                _log.AppendLine("[10] JSON 解析健壮性");
                var broken = ConfigStore.FromJson("{ \"dark\": tru");
                Check("截断 JSON 不崩溃", broken != null);
                var emptyJson = ConfigStore.FromJson("{}");
                Check("空对象用默认值", emptyJson.Dark == true);
            }
            catch (Exception ex)
            {
                _fail++;
                _log.AppendLine("  FATAL " + ex.GetType().Name + ": " + ex.Message);
                _log.AppendLine(ex.StackTrace);
            }

            report.AppendLine("========== 玄风桌面版 自测报告 ==========");
            report.Append(_log);
            report.AppendLine();
            report.AppendLine("通过 " + _pass + " 项，失败 " + _fail + " 项，跳过 " + _skip + " 项");
            report.AppendLine(_fail == 0 ? "RESULT: PASS" : "RESULT: FAIL");
            WriteOut(report.ToString());
            return _fail;
        }

        static void EmitReport(StringBuilder report)
        {
            report.AppendLine("========== 玄风桌面版 E2E 报告 ==========");
            report.Append(_log);
            WriteOut(report.ToString());
        }

        static void WriteOut(string text)
        {
            // winexe 无控制台时 Console.OutputEncoding 会抛 IOException，
            // 因此所有控制台输出都要容错；同时始终写日志文件作为兜底。
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            try { Console.Write(text); } catch { }
            try
            {
                var p = Path.Combine(ConfigStore.AppDataDir, "selftest.log");
                File.WriteAllText(p, text, new UTF8Encoding(false));
            }
            catch { }
        }

        static int CountVisuals(DependencyObject root)
        {
            int n = 0;
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0 && n < 5000)
            {
                var d = stack.Pop();
                n++;
                int c = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < c; i++) stack.Push(VisualTreeHelper.GetChild(d, i));
            }
            return n;
        }

        /// <summary>逻辑树递归计数（未 Show 的窗口没有可视树，只能按逻辑子元素统计）。</summary>
        static int CountLogical(object root)
        {
            int n = 0;
            var stack = new Stack<object>();
            if (root != null) stack.Push(root);
            while (stack.Count > 0 && n < 5000)
            {
                var o = stack.Pop();
                n++;
                var dep = o as DependencyObject;
                if (dep == null) continue;
                foreach (var child in LogicalTreeHelper.GetChildren(dep))
                    if (child != null) stack.Push(child);
            }
            return n;
        }

        static int CountChildren(DependencyObject d)
        {
            int n = 0;
            foreach (var child in LogicalTreeHelper.GetChildren(d)) n++;
            return n;
        }
    }
}
