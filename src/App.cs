using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace XuanFengDesk
{
    /// <summary>应用单例：全局配置、当前实例、运行时、日志总线、自检。</summary>
    public static class App
    {
        public static AppConfig Conf;
        public static InstanceConfig Active;
        public static ServerLayout Layout;
        public static ServerRuntime Runtime;
        public static MainWindow Win;

        public static event Action InstanceChanged;
        public static event Action<string, string> ServerOutput;   // (instanceId, line)

        static readonly List<string> _log = new List<string>(20000);
        static readonly object _logGate = new object();

        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest")
            {
                Environment.ExitCode = SelfTest.Run(args);
                return;
            }

            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.DispatcherUnhandledException += (s, e) =>
            {
                try
                {
                    MessageBox.Show("未处理异常：\n" + e.Exception.Message + "\n\n" + e.Exception.StackTrace,
                        "玄风桌面版", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                catch { }
                e.Handled = true;
            };

            Conf = ConfigStore.Load();
            Theme.IsDark = Conf.Dark;
            Theme.Accent = ParseColor(Conf.Accent, Theme.Accent);

            Win = new MainWindow();
            Win.Show();

            // 命令行：xuanfeng.exe <服务端目录>  → 直接导入并启动
            if (args.Length > 0 && Directory.Exists(args[0]))
            {
                var inst = ImportFolder(args[0]);
                if (inst != null) SelectInstance(inst.Id);
            }
            else if (Conf.Instances.Count > 0)
            {
                var last = Conf.Instances.Find(x => x.Id == Conf.LastInstance) ?? Conf.Instances[0];
                SelectInstance(last.Id);
            }

            app.Run(Win);
        }

        public static Color ParseColor(string hex, Color def)
        {
            try
            {
                if (string.IsNullOrEmpty(hex)) return def;
                var c = (Color)ColorConverter.ConvertFromString(hex);
                return c;
            }
            catch { return def; }
        }

        public static string Hex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        // ---------------- 实例管理 ----------------
        static string NameFromDir(string dir)
        {
            var n = Path.GetFileName(dir.TrimEnd('\\'));
            return string.IsNullOrEmpty(n) ? "服务端" : n;
        }

        public static InstanceConfig ImportFolder(string dir)
        {
            dir = Path.GetFullPath(dir).TrimEnd('\\');
            var exist = Conf.Instances.Find(x => string.Equals(x.Dir, dir, StringComparison.OrdinalIgnoreCase));
            if (exist != null) return exist;

            var layout = ServerScanner.Scan(dir);
            if (!layout.EntryFound) return null;

            var inst = new InstanceConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = NameFromDir(dir),
                Kind = layout.Kind,
                Dir = dir,
                Entry = layout.Entry,
                PhpPath = layout.PhpExe ?? "",
                JavaPath = layout.JavaExe ?? "",
                CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Motd = layout.Motd,
                Port = layout.Port
            };
            Conf.Instances.Add(inst);
            ConfigStore.Save(Conf);
            var h = InstanceChanged; if (h != null) h();
            return inst;
        }

        public static InstanceConfig CreateInstance(string name, string parentDir)
        {
            var safe = Sanitize(name);
            var dir = Path.Combine(parentDir, safe);
            int n = 1;
            while (Directory.Exists(dir)) { dir = Path.Combine(parentDir, safe + "-" + (++n)); }
            Directory.CreateDirectory(dir);
            var inst = new InstanceConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Kind = "pocketmine",
                Dir = dir,
                CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                JavaArgs = "-Xms512M -Xmx1G"
            };
            Conf.Instances.Add(inst);
            ConfigStore.Save(Conf);
            var h = InstanceChanged; if (h != null) h();
            return inst;
        }

        static string Sanitize(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return string.IsNullOrWhiteSpace(s) ? "instance" : s.Trim();
        }

        public static void RemoveInstance(InstanceConfig inst, bool deleteFiles)
        {
            if (Active != null && Active.Id == inst.Id) StopInstance(true);
            Conf.Instances.Remove(inst);
            if (string.Equals(Conf.LastInstance, inst.Id, StringComparison.OrdinalIgnoreCase)) Conf.LastInstance = "";
            ConfigStore.Save(Conf);
            if (deleteFiles)
            {
                try { if (Directory.Exists(inst.Dir)) Directory.Delete(inst.Dir, true); } catch { }
            }
            if (Active != null && Active.Id == inst.Id) { Active = null; Layout = null; }
            var h = InstanceChanged; if (h != null) h();
        }

        public static void SelectInstance(string id)
        {
            var inst = Conf.Instances.Find(x => x.Id == id);
            if (inst == null) return;
            if (Active != null && Active.Id != id) StopInstance(true);
            Active = inst;
            Conf.LastInstance = id;
            ConfigStore.Save(Conf);
            Layout = ServerScanner.Scan(inst.Dir);
            // 回填自动识别结果
            if (string.IsNullOrEmpty(inst.Entry) && Layout.EntryFound) inst.Entry = Layout.Entry;
            if (string.IsNullOrEmpty(inst.PhpPath) && Layout.PhpExe != null) inst.PhpPath = Layout.PhpExe;
            if (string.IsNullOrEmpty(inst.JavaPath) && Layout.JavaExe != null) inst.JavaPath = Layout.JavaExe;
            var h = InstanceChanged; if (h != null) h();
        }

        public static void RescanActive()
        {
            if (Active == null) return;
            Layout = ServerScanner.Scan(Active.Dir);
            var h = InstanceChanged; if (h != null) h();
        }

        /// <summary>
        /// 闪退诊断：进程启动后极短时间内退出且无任何输出，几乎必然是加载器层面失败。
        /// 直接对解释器做一次探测，把真实退出码翻译成人话写进控制台——
        /// 这正是原版 CMD 脚本“双击闪退、毫无提示”的痛点。
        /// </summary>
        public static void DiagnoseFlashExit(int code, string interpreter)
        {
            if (string.IsNullOrEmpty(interpreter) || !File.Exists(interpreter)) return;
            AppendLog("── 闪退诊断 ──");
            var probe = PeInspector.ProbeLaunch(interpreter, Path.GetDirectoryName(interpreter));
            AppendLog("解释器探测：" + probe);
            if (Layout != null && Layout.PhpDiag != null && Layout.PhpDiag.Missing.Count > 0)
            {
                AppendLog("导入表缺失 " + Layout.PhpDiag.Missing.Count + " 项，例如：");
                for (int i = 0; i < Layout.PhpDiag.Missing.Count && i < 3; i++)
                    AppendLog("   · " + Layout.PhpDiag.Missing[i].Module);
                AppendLog("修复：仪表盘 → 运行环境卡片 →「安装运行库」，装完点「重新扫描」。");
            }
            else
            {
                AppendLog("未发现静态依赖缺口；请检查 php.ini 的 extension 配置与扩展位数是否匹配。");
            }
        }

        // ---------------- 运行控制 ----------------
        public static bool StartInstance(out string error)
        {
            error = null;
            if (Active == null) { error = "未选择实例"; return false; }
            if (Runtime != null && Runtime.Running) { error = "该实例已在运行"; return false; }
            Layout = ServerScanner.Scan(Active.Dir);

            var rt = new ServerRuntime { InstanceId = Active.Id };
            rt.OutputLine += line =>
            {
                AppendLog(line);
                var h = ServerOutput; if (h != null) h(Active != null ? Active.Id : "", line);
            };
            rt.Exited += code =>
            {
                var uptime = DateTime.Now - rt.StartedAt;
                AppendLog("── 进程已退出，代码 " + code + " " + (code == 0 ? "(正常)" : "(异常)") + " ──");
                // 启动不足 3 秒且非正常退出 → 加载器层失败，自动给出可执行诊断
                if (code != 0 && uptime.TotalSeconds < 3)
                {
                    var interp = Layout != null ? (Layout.Kind == "nukkit" ? Layout.JavaExe : Layout.PhpExe) : null;
                    DiagnoseFlashExit(code, interp);
                }
                var ar = Active;
                if (ar != null) { ar.LastRunAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); ar.TotalRuns++; ConfigStore.Save(Conf); }
                var del = 0;
                if (Win != null)
                {
                    Win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        Win.RefreshAll();
                        if (ar != null && ar.AutoRestart == 1 && code != 0 && del++ < 3)
                        {
                            Win.Toast("实例异常退出，正在自动重启…", false);
                            string e2; System.Threading.Thread.Sleep(2500);
                            StartInstance(out e2);
                        }
                    }));
                }
                else
                {
                    AppendLog("（无界面模式）进程退出码 " + code);
                }
            };
            Runtime = rt;
            if (!rt.Start(Active, Layout, out error))
            {
                AppendLog("启动失败：" + error);
                Runtime = null;
                return false;
            }
            AppendLog("══ 启动实例 " + Active.Name + " ══");
            AppendLog("解释器：" + (Layout.Kind == "nukkit" ? Layout.JavaExe : Layout.PhpExe));
            AppendLog("入口：" + Layout.EntryFull);
            if (Layout.PhpDiag != null && Layout.PhpDiag.Missing.Count > 0)
            {
                AppendLog("⚠ 依赖预检：PHP 缺失 " + Layout.PhpDiag.Missing.Count + " 个 DLL（"
                    + Layout.PhpDiag.Missing[0].Module + " 等）。若进程立刻退出，请先装运行库。");
            }
            var hh = InstanceChanged; if (hh != null) hh();
            return true;
        }

        public static void StopInstance(bool force = false)
        {
            if (Runtime == null) return;
            var rt = Runtime;
            Runtime = null;
            try
            {
                if (force) rt.KillTree();
                else rt.Stop();
            }
            catch { }
            var h = InstanceChanged; if (h != null) h();
        }

        public static void SendCommand(string cmd)
        {
            if (Runtime == null || !Runtime.Running) { AppendLog("实例未运行，命令未发送：" + cmd); return; }
            AppendLog("» " + cmd);
            Runtime.Send(cmd);
        }

        // ---------------- 日志 ----------------
        public static void AppendLog(string line)
        {
            lock (_logGate)
            {
                _log.Add(line);
                int cap = Conf != null && Conf.LogBufferLines > 0 ? Conf.LogBufferLines : 20000;
                if (_log.Count > cap) _log.RemoveRange(0, _log.Count - cap);
            }
        }

        public static string[] SnapshotLog()
        {
            lock (_logGate) return _log.ToArray();
        }

        public static void ClearLog()
        {
            lock (_logGate) _log.Clear();
        }
    }
}
