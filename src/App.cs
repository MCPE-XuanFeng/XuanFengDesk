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
        public static MainWindow Win;

        /// <summary>
        /// 运行中的实例表：实例 Id → 运行时。
        /// v1.0 用单个 Runtime 字段，导致同一时刻只能跑一个服务端；
        /// 改为字典后支持多实例并行，且日志按实例分流。
        /// </summary>
        static readonly Dictionary<string, ServerRuntime> _runtimes = new Dictionary<string, ServerRuntime>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, ServerLayout> _layouts = new Dictionary<string, ServerLayout>(StringComparer.OrdinalIgnoreCase);
        static readonly object _rtGate = new object();

        /// <summary>当前选中实例的运行时（兼容 v1.0 调用点）。</summary>
        public static ServerRuntime Runtime
        {
            get
            {
                lock (_rtGate)
                {
                    if (Active == null) return null;
                    ServerRuntime rt;
                    return _runtimes.TryGetValue(Active.Id, out rt) ? rt : null;
                }
            }
        }

        /// <summary>当前选中实例的扫描结果（兼容 v1.0 调用点）。</summary>
        public static ServerLayout Layout
        {
            get
            {
                lock (_rtGate)
                {
                    if (Active == null) return null;
                    ServerLayout l;
                    return _layouts.TryGetValue(Active.Id, out l) ? l : null;
                }
            }
        }

        public static void SetLayout(string id, ServerLayout layout)
        {
            if (id == null) return;
            lock (_rtGate) _layouts[id] = layout;
        }

        public static ServerRuntime GetRuntime(string id)
        {
            if (id == null) return null;
            lock (_rtGate)
            {
                ServerRuntime rt;
                return _runtimes.TryGetValue(id, out rt) ? rt : null;
            }
        }

        public static bool IsRunning(string id)
        {
            var rt = GetRuntime(id);
            return rt != null && rt.Running;
        }

        public static int RunningCount
        {
            get
            {
                lock (_rtGate)
                {
                    int n = 0;
                    foreach (var kv in _runtimes) { try { if (kv.Value.Running) n++; } catch { } }
                    return n;
                }
            }
        }

        public static List<string> RunningIds()
        {
            var list = new List<string>();
            lock (_rtGate)
            {
                foreach (var kv in _runtimes) { try { if (kv.Value.Running) list.Add(kv.Key); } catch { } }
            }
            return list;
        }

        public static event Action InstanceChanged;
        public static event Action<string, string> ServerOutput;   // (instanceId, line)

        // 按实例分流的日志缓冲
        static readonly Dictionary<string, List<string>> _logs = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        static readonly object _logGate = new object();

        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == "--selftest" || args[0] == "--selftest-json"))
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

            // 启动后台调度器（定时备份）；无启用项时也会常驻，只是不做事
            bool anyAutoBackup = Conf.Instances.Exists(x => x.AutoBackupHours > 0);
            Scheduler.BackupCompleted += (name, path, err) =>
            {
                if (Win == null) return;
                Win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (path != null) Win.Toast("已自动备份「" + name + "」");
                    else Win.Toast("自动备份「" + name + "」失败：" + err, false);
                }));
            };
            if (anyAutoBackup) Scheduler.Start();

            app.Run(Win);

            // 退出时停掉后台线程，避免进程残留
            Scheduler.Stop();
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
            StopInstance(inst.Id, true);
            lock (_rtGate) { _runtimes.Remove(inst.Id); _layouts.Remove(inst.Id); }
            lock (_logGate) _logs.Remove(inst.Id);
            Conf.Instances.Remove(inst);
            if (string.Equals(Conf.LastInstance, inst.Id, StringComparison.OrdinalIgnoreCase)) Conf.LastInstance = "";
            ConfigStore.Save(Conf);
            if (deleteFiles)
            {
                try { if (Directory.Exists(inst.Dir)) Directory.Delete(inst.Dir, true); } catch { }
            }
            if (Active != null && Active.Id == inst.Id) Active = null;
            var h = InstanceChanged; if (h != null) h();
        }

        public static void SelectInstance(string id)
        {
            var inst = Conf.Instances.Find(x => x.Id == id);
            if (inst == null) return;
            // 注意：v1.0 在这里会停掉其它实例，多实例并行后不再这么做
            Active = inst;
            Conf.LastInstance = id;
            ConfigStore.Save(Conf);
            var layout = ServerScanner.Scan(inst.Dir);
            SetLayout(inst.Id, layout);
            // 回填自动识别结果
            if (string.IsNullOrEmpty(inst.Entry) && layout.EntryFound) inst.Entry = layout.Entry;
            if (string.IsNullOrEmpty(inst.PhpPath) && layout.PhpExe != null) inst.PhpPath = layout.PhpExe;
            if (string.IsNullOrEmpty(inst.JavaPath) && layout.JavaExe != null) inst.JavaPath = layout.JavaExe;
            var h = InstanceChanged; if (h != null) h();
        }

        public static void RescanActive()
        {
            if (Active == null) return;
            SetLayout(Active.Id, ServerScanner.Scan(Active.Dir));
            var h = InstanceChanged; if (h != null) h();
        }

        public static void Rescan(string id)
        {
            var inst = Conf.Instances.Find(x => x.Id == id);
            if (inst == null) return;
            SetLayout(id, ServerScanner.Scan(inst.Dir));
            var h = InstanceChanged; if (h != null) h();
        }

        /// <summary>
        /// 闪退诊断：进程启动后极短时间内退出且无任何输出，几乎必然是加载器层面失败。
        /// 直接对解释器做一次探测，把真实退出码翻译成人话写进控制台——
        /// 这正是原版 CMD 脚本“双击闪退、毫无提示”的痛点。
        /// </summary>
        public static void DiagnoseFlashExit(string instId, int code, string interpreter)
        {
            if (string.IsNullOrEmpty(interpreter) || !File.Exists(interpreter)) return;
            AppendLog(instId, "── 闪退诊断 ──");
            var probe = PeInspector.ProbeLaunch(interpreter, Path.GetDirectoryName(interpreter));
            AppendLog(instId, "解释器探测：" + probe);
            ServerLayout layout;
            lock (_rtGate) _layouts.TryGetValue(instId ?? "", out layout);
            if (layout != null && layout.PhpDiag != null && layout.PhpDiag.Missing.Count > 0)
            {
                AppendLog(instId, "导入表缺失 " + layout.PhpDiag.Missing.Count + " 项，例如：");
                for (int i = 0; i < layout.PhpDiag.Missing.Count && i < 3; i++)
                    AppendLog(instId, "   · " + layout.PhpDiag.Missing[i].Module);
                AppendLog(instId, "修复：仪表盘 → 运行环境卡片 →「安装运行库」，装完点「重新扫描」。");
            }
            else
            {
                AppendLog(instId, "未发现静态依赖缺口；请检查 php.ini 的 extension 配置与扩展位数是否匹配。");
            }
        }

        // ---------------- 运行控制 ----------------
        static int _restartBudget = 3;

        /// <summary>启动当前选中实例。</summary>
        public static bool StartInstance(out string error)
        {
            if (Active == null) { error = "未选择实例"; return false; }
            return StartInstance(Active.Id, out error);
        }

        /// <summary>启动指定实例（多实例并行：每个实例独立持有一个 ServerRuntime）。</summary>
        public static bool StartInstance(string id, out string error)
        {
            error = null;
            var inst = Conf.Instances.Find(x => x.Id == id);
            if (inst == null) { error = "实例不存在"; return false; }
            if (IsRunning(id)) { error = "该实例已在运行"; return false; }

            var layout = ServerScanner.Scan(inst.Dir);
            SetLayout(id, layout);

            var rt = new ServerRuntime { InstanceId = id };
            var instId = id;
            rt.OutputLine += line =>
            {
                AppendLog(instId, line);
                var h = ServerOutput; if (h != null) h(instId, line);
            };
            rt.Exited += code =>
            {
                var uptime = DateTime.Now - rt.StartedAt;
                AppendLog(instId, "── 进程已退出，代码 " + code + " " + (code == 0 ? "(正常)" : "(异常)") + " ──");
                // 启动不足 3 秒且非正常退出 → 加载器层失败，自动给出可执行诊断
                if (code != 0 && uptime.TotalSeconds < 3)
                {
                    var interp = layout.Kind == "nukkit" ? layout.JavaExe : layout.PhpExe;
                    DiagnoseFlashExit(instId, code, interp);
                }
                inst.LastRunAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                inst.TotalRuns++;
                ConfigStore.Save(Conf);
                lock (_rtGate) _runtimes.Remove(instId);

                if (Win != null)
                {
                    Win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        Win.RefreshAll();
                        if (inst.AutoRestart == 1 && code != 0 && _restartBudget > 0)
                        {
                            _restartBudget--;
                            Win.Toast("「" + inst.Name + "」异常退出，正在自动重启（剩余 " + _restartBudget + " 次）…", false);
                            System.Threading.Thread.Sleep(2500);
                            string e2; StartInstance(instId, out e2);
                        }
                    }));
                }
                else
                {
                    AppendLog(instId, "（无界面模式）进程退出码 " + code);
                }
            };

            lock (_rtGate) _runtimes[id] = rt;
            if (!rt.Start(inst, layout, out error))
            {
                AppendLog(id, "启动失败：" + error);
                lock (_rtGate) _runtimes.Remove(id);
                return false;
            }
            AppendLog(id, "══ 启动实例 " + inst.Name + " ══");
            AppendLog(id, "解释器：" + (layout.Kind == "nukkit" ? layout.JavaExe : layout.PhpExe));
            AppendLog(id, "入口：" + layout.EntryFull);
            if (layout.PhpDiag != null && layout.PhpDiag.Missing.Count > 0)
            {
                AppendLog(id, "⚠ 依赖预检：PHP 缺失 " + layout.PhpDiag.Missing.Count + " 个 DLL（"
                    + layout.PhpDiag.Missing[0].Module + " 等）。若进程立刻退出，请先装运行库。");
            }
            var hh = InstanceChanged; if (hh != null) hh();
            return true;
        }

        /// <summary>停止当前选中实例。</summary>
        public static void StopInstance(bool force = false)
        {
            if (Active == null) return;
            StopInstance(Active.Id, force);
        }

        /// <summary>停止指定实例。</summary>
        public static void StopInstance(string id, bool force = false)
        {
            ServerRuntime rt;
            lock (_rtGate)
            {
                if (!_runtimes.TryGetValue(id ?? "", out rt)) return;
                _runtimes.Remove(id);
            }
            try
            {
                if (force) rt.KillTree();
                else rt.Stop();
            }
            catch { }
            var h = InstanceChanged; if (h != null) h();
        }

        public static void StopAll(bool force)
        {
            foreach (var id in RunningIds()) StopInstance(id, force);
        }

        /// <summary>向当前选中实例发送命令。</summary>
        public static void SendCommand(string cmd)
        {
            if (Active == null) { AppendLog(null, "未选择实例，命令未发送：" + cmd); return; }
            SendCommand(Active.Id, cmd);
        }

        public static void SendCommand(string id, string cmd)
        {
            var rt = GetRuntime(id);
            if (rt == null || !rt.Running)
            {
                AppendLog(id, "实例未运行，命令未发送：" + cmd);
                return;
            }
            AppendLog(id, "» " + cmd);
            rt.Send(cmd);
        }

        // ---------------- 日志 ----------------
        static List<string> LogBucket(string id)
        {
            var key = id ?? "__global__";
            List<string> list;
            if (!_logs.TryGetValue(key, out list))
            {
                list = new List<string>(4096);
                _logs[key] = list;
            }
            return list;
        }

        public static void AppendLog(string line)
        {
            if (Active != null) AppendLog(Active.Id, line);
            else AppendLog(null, line);
        }

        public static void AppendLog(string id, string line)
        {
            lock (_logGate)
            {
                var list = LogBucket(id);
                list.Add(line);
                int cap = Conf != null && Conf.LogBufferLines > 0 ? Conf.LogBufferLines : 20000;
                if (list.Count > cap) list.RemoveRange(0, list.Count - cap);
            }
        }

        public static string[] SnapshotLog()
        {
            return SnapshotLog(Active != null ? Active.Id : null);
        }

        public static string[] SnapshotLog(string id)
        {
            lock (_logGate) return LogBucket(id).ToArray();
        }

        public static void ClearLog()
        {
            ClearLog(Active != null ? Active.Id : null);
        }

        public static void ClearLog(string id)
        {
            lock (_logGate) LogBucket(id).Clear();
        }
    }
}
