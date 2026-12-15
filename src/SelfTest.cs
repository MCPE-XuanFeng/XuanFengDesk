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
                var dir2 = args.Length > 3 ? args[3] : null;
                bool e2e = args.Length > 2 && args[2] == "--run";
                if (dir != null && Directory.Exists(dir))
                {
                    var inst = App.ImportFolder(dir);
                    App.SelectInstance(inst != null ? inst.Id : "");
                }
                if (dir2 != null && Directory.Exists(dir2))
                {
                    var inst2 = App.ImportFolder(dir2);
                    if (inst2 != null) App.Rescan(inst2.Id);
                }

                if (e2e)
                {
                    _log.AppendLine("[E2E] 多实例并行启动 / 命令 / 停止");
                    var ids = new List<string>();
                    foreach (var i in App.Conf.Instances)
                    {
                        if (Directory.Exists(i.Dir)) ids.Add(i.Id);
                    }
                    _log.AppendLine("  待启动实例数：" + ids.Count);
                    foreach (var id in ids)
                    {
                        var inst = App.Conf.Instances.Find(x => x.Id == id);
                        _log.AppendLine("  -- " + inst.Name + " @ " + inst.Dir);
                        string err1;
                        bool ok1 = App.StartInstance(id, out err1);
                        _log.AppendLine("     StartInstance=" + ok1 + (err1 != null ? "  err=" + err1 : ""));
                    }

                    // 并行期间：各实例应有独立运行时与独立日志
                    System.Threading.Thread.Sleep(2200);
                    _log.AppendLine("  运行中实例数 = " + App.RunningCount + "  （期望 " + ids.Count + "）");

                    foreach (var id in ids)
                    {
                        var inst = App.Conf.Instances.Find(x => x.Id == id);
                        var rt = App.GetRuntime(id);
                        var snap = App.SnapshotLog(id);
                        _log.AppendLine("     [" + inst.Name + "] runtime=" + (rt != null ? "有" : "无")
                            + " running=" + App.IsRunning(id)
                            + " 日志行数=" + snap.Length);
                        foreach (var l in snap) _log.AppendLine("        | " + l);
                        App.SendCommand(id, "version");
                    }
                    System.Threading.Thread.Sleep(900);

                    // 日志隔离校验：A 的日志里不应出现 B 的独有内容
                    if (ids.Count >= 2)
                    {
                        var a = App.SnapshotLog(ids[0]);
                        var b = App.SnapshotLog(ids[1]);
                        bool crossTalk = false;
                        var bText = string.Join("\n", b);
                        foreach (var line in a)
                        {
                            if (line.Contains("══ 启动实例 ") && bText.Contains(line)) crossTalk = true;
                        }
                        Check("实例日志无串台", !crossTalk);
                        Check("两个实例都已登记运行时", App.GetRuntime(ids[0]) != null && App.GetRuntime(ids[1]) != null);
                    }

                    foreach (var id in ids) App.StopInstance(id);
                    System.Threading.Thread.Sleep(1200);
                    _log.AppendLine("  停止后运行中实例数 = " + App.RunningCount);
                    Check("E2E 全程未抛异常", true);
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
                foreach (var key in new[] { "dashboard", "console", "files", "plugins", "backup", "settings" })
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

                _log.AppendLine("[11] 备份服务");
                try
                {
                    var bkRoot = Path.Combine(Path.GetTempPath(), "xf_bk_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(bkRoot);
                    // 造一个假实例目录
                    Directory.CreateDirectory(Path.Combine(bkRoot, "plugins"));
                    Directory.CreateDirectory(Path.Combine(bkRoot, "worlds"));
                    Directory.CreateDirectory(Path.Combine(bkRoot, "tmp"));
                    File.WriteAllText(Path.Combine(bkRoot, "server.properties"), "motd=测试服\nserver-port=19132\n", new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(bkRoot, "plugins", "a.phar"), "PHAR", Encoding.ASCII);
                    File.WriteAllText(Path.Combine(bkRoot, "worlds", "level.dat"), "WORLD", Encoding.ASCII);
                    File.WriteAllText(Path.Combine(bkRoot, "tmp", "junk.tmp"), "JUNK", Encoding.ASCII);

                    var fake = new InstanceConfig { Id = "bk", Name = "备份测试", Kind = "pocketmine", Dir = bkRoot };
                    string bkErr;
                    var zipPath = BackupService.Create(fake, false, true, null, out bkErr);
                    Check("创建备份", zipPath != null && File.Exists(zipPath), bkErr ?? Path.GetFileName(zipPath ?? ""));

                    if (zipPath != null)
                    {
                        // 校验内容：应含 properties/worlds，不含 tmp 与 phar
                        bool hasProps = false, hasWorld = false, hasTmp = false, hasPhar = false;
                        using (var z = System.IO.Compression.ZipFile.OpenRead(zipPath))
                        {
                            foreach (var e in z.Entries)
                            {
                                var n2 = e.FullName.Replace('\\', '/');
                                if (n2.EndsWith("server.properties")) hasProps = true;
                                if (n2.Contains("worlds/level.dat")) hasWorld = true;
                                if (n2.Contains("tmp/")) hasTmp = true;
                                if (n2.EndsWith(".phar")) hasPhar = true;
                            }
                        }
                        Check("备份含配置文件", hasProps);
                        Check("备份含世界存档", hasWorld);
                        Check("备份跳过 tmp 目录", !hasTmp);
                        Check("备份跳过 phar 内核", !hasPhar);

                        // 还原到新目录
                        var restoreTo = Path.Combine(bkRoot, "..", "xf_restore_" + Guid.NewGuid().ToString("N"));
                        restoreTo = Path.GetFullPath(restoreTo);
                        string rErr;
                        int n = BackupService.Restore(zipPath, restoreTo, true, out rErr);
                        Check("还原文件数 > 0", n > 0, n + " 个");
                        Check("还原后配置存在", File.Exists(Path.Combine(restoreTo, "server.properties")));
                        Check("还原后世界存在", File.Exists(Path.Combine(restoreTo, "worlds", "level.dat")));
                        var restoredText = File.ReadAllText(Path.Combine(restoreTo, "server.properties"));
                        Check("还原内容一致", restoredText.Contains("motd=测试服"));

                        BackupService.Delete(zipPath);
                        Check("删除备份", !File.Exists(zipPath));
                        try { Directory.Delete(restoreTo, true); } catch { }
                    }
                    try { Directory.Delete(bkRoot, true); } catch { }
                }
                catch (Exception ex) { Check("备份服务整体", false, ex.Message); }

                _log.AppendLine("[12] 多实例运行表");
                try
                {
                    var beforeCount = App.RunningCount;
                    Check("RunningCount 可读取", beforeCount >= 0, beforeCount + " 个在运行");
                    Check("未运行实例查询", App.IsRunning("不存在的实例") == false);
                    Check("未运行实例取 Runtime 为 null", App.GetRuntime("不存在的实例") == null);
                    // 日志按实例隔离
                    App.AppendLog("inst-A", "A 的行");
                    App.AppendLog("inst-B", "B 的行");
                    var la = App.SnapshotLog("inst-A");
                    var lb = App.SnapshotLog("inst-B");
                    bool okA = false, okB = false, leak = false;
                    foreach (var s in la) { if (s.Contains("A 的行")) okA = true; if (s.Contains("B 的行")) leak = true; }
                    foreach (var s in lb) { if (s.Contains("B 的行")) okB = true; }
                    Check("日志按实例隔离 A", okA && !leak);
                    Check("日志按实例隔离 B", okB);
                    App.ClearLog("inst-A");
                    Check("清空单实例日志", App.SnapshotLog("inst-A").Length == 0);
                    Check("不影响其他实例日志", App.SnapshotLog("inst-B").Length > 0);
                }
                catch (Exception ex) { Check("多实例运行表整体", false, ex.Message); }

                _log.AppendLine("[13] 实例分组与标签");
                try
                {
                    var g1 = new InstanceConfig { Id = "g1", Name = "分组实例A", Group = "生存服", Dir = Path.GetTempPath() };
                    var g2 = new InstanceConfig { Id = "g2", Name = "分组实例B", Group = "生存服", Dir = Path.GetTempPath() };
                    var g3 = new InstanceConfig { Id = "g3", Name = "分组实例C", Group = "", Dir = Path.GetTempPath() };
                    App.Conf.Instances.Add(g1);
                    App.Conf.Instances.Add(g2);
                    App.Conf.Instances.Add(g3);

                    // 序列化往返应保留分组
                    var round = ConfigStore.FromJson(ConfigStore.ToJson(App.Conf));
                    var r1 = round.Instances.Find(x => x.Id == "g1");
                    var r3 = round.Instances.Find(x => x.Id == "g3");
                    Check("分组字段往返保留", r1 != null && r1.Group == "生存服", r1 != null ? r1.Group : "null");
                    Check("空分组往返保留", r3 != null && r3.Group == "");

                    // 分组归类逻辑
                    var groups = new List<string>();
                    foreach (var i in App.Conf.Instances)
                    {
                        var gg = (i.Group ?? "").Trim();
                        if (gg.Length > 0 && !groups.Contains(gg)) groups.Add(gg);
                    }
                    Check("不同分组数统计", groups.Count == 1, groups.Count + " 组");
                    int inGroup = App.Conf.Instances.FindAll(x => (x.Group ?? "").Trim() == "生存服").Count;
                    Check("组内实例数", inGroup == 2, inGroup + " 个");

                    App.Conf.Instances.Remove(g1);
                    App.Conf.Instances.Remove(g2);
                    App.Conf.Instances.Remove(g3);
                }
                catch (Exception ex) { Check("分组整体", false, ex.Message); }

                _log.AppendLine("[14] 定时备份配置");
                try
                {
                    var b = new InstanceConfig
                    {
                        Id = "sched", Name = "定时测试", Dir = Path.GetTempPath(),
                        AutoBackupHours = 6, KeepBackups = 5, BackupIncludeWorlds = true,
                        LastBackupAt = ""
                    };
                    Check("未到期间隔显示待首次", Scheduler.NextBackupText(b) == "待首次备份", Scheduler.NextBackupText(b));
                    b.LastBackupAt = DateTime.Now.AddHours(-3).ToString("yyyy-MM-dd HH:mm:ss");
                    var next3 = Scheduler.NextBackupText(b);
                    Check("已过 3 小时显示倒计时", next3.Contains("小时") || next3.Contains("分钟"), next3);
                    b.LastBackupAt = DateTime.Now.AddHours(-10).ToString("yyyy-MM-dd HH:mm:ss");
                    Check("超期显示即将执行", Scheduler.NextBackupText(b) == "即将执行", Scheduler.NextBackupText(b));
                    b.AutoBackupHours = 0;
                    Check("关闭时显示未启用", Scheduler.NextBackupText(b) == "未启用", Scheduler.NextBackupText(b));
                    Check("null 安全", Scheduler.NextBackupText(null) == "未启用");

                    // 配置字段往返
                    App.Conf.Instances.Add(b);
                    var rb = ConfigStore.FromJson(ConfigStore.ToJson(App.Conf)).Instances.Find(x => x.Id == "sched");
                    Check("AutoBackupHours 往返", rb != null && rb.AutoBackupHours == 0);
                    Check("KeepBackups 往返", rb != null && rb.KeepBackups == 5);
                    App.Conf.Instances.Remove(b);
                }
                catch (Exception ex) { Check("定时备份配置整体", false, ex.Message); }

                _log.AppendLine("[15] 服务器状态探测（UDP ping）");
                try
                {
                    // 起一个本地 UDP 监听，模拟 MCPE 服务端响应，验证协议解析
                    var listener = new System.Net.Sockets.UdpClient(0);
                    int port = ((System.Net.IPEndPoint)listener.Client.LocalEndPoint).Port;
                    var serverTask = System.Threading.Tasks.Task.Run(() =>
                    {
                        try
                        {
                            var remote = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                            var req = listener.Receive(ref remote);
                            if (req.Length > 0 && req[0] == 0x01)
                            {
                                var payload = System.Text.Encoding.UTF8.GetBytes(
                                    "MCPE;玄风测试服;70;0.14.3;3;10;123456789;world;Survival;1;19132;19133;");
                                var magic = new byte[] { 0x00,0xff,0xff,0x00,0xfe,0xfe,0xfe,0xfe,
                                                         0xfd,0xfd,0xfd,0xfd,0x12,0x34,0x56,0x78 };
                                var resp = new List<byte>();
                                resp.Add(0x1C);
                                for (int i = 0; i < 8; i++) resp.Add(0);   // time
                                for (int i = 0; i < 8; i++) resp.Add(0);   // server guid
                                resp.AddRange(magic);
                                resp.Add((byte)(payload.Length >> 8));
                                resp.Add((byte)(payload.Length & 0xFF));
                                resp.AddRange(payload);
                                listener.Send(resp.ToArray(), resp.Count, remote);
                            }
                        }
                        catch { }
                    });

                    var st = ServerPinger.Ping("127.0.0.1", port, 2000);
                    serverTask.Wait(2500);
                    try { listener.Close(); } catch { }

                    Check("探测有响应", st.Online, st.Error);
                    Check("MOTD 解析正确", st.Motd == "玄风测试服", st.Motd);
                    Check("在线人数解析", st.Players == 3, st.Players.ToString());
                    Check("最大人数解析", st.MaxPlayers == 10, st.MaxPlayers.ToString());
                    Check("版本解析", st.Version == "0.14.3", st.Version);
                    Check("游戏模式解析", st.GameMode == "Survival", st.GameMode);
                    Check("玩家文本格式", st.PlayersText == "3/10", st.PlayersText);
                    Check("延迟已测量", st.LatencyMs >= 0, st.LatencyMs + " ms");

                    // 无人监听时应优雅失败而非抛异常
                    var dead = ServerPinger.Ping("127.0.0.1", 1, 400);
                    Check("无响应时优雅失败", !dead.Online && dead.Error.Length > 0, dead.Error);
                }
                catch (Exception ex) { Check("状态探测整体", false, ex.Message); }

                _log.AppendLine("[16] 多实例真实并发（不依赖 PHP 运行库）");
                try
                {
                    // 用 ping 制造外部进程：ping -n 20 127.0.0.1 约持续 19 秒，
                    // 不像 timeout 那样要求真实控制台，因此适合在无窗口环境验证并发。
                    var pingExe = Path.Combine(Path.Combine(Environment.SystemDirectory, ".."), @"System32\PING.EXE");
                    if (!File.Exists(pingExe)) pingExe = Path.Combine(Environment.SystemDirectory, "ping.exe");
                    Check("找到 ping.exe", File.Exists(pingExe), pingExe);

                    var rtA = new ServerRuntime { InstanceId = "e2e-A" };
                    var rtB = new ServerRuntime { InstanceId = "e2e-B" };
                    string eA, eB;
                    bool okA = rtA.StartRaw(pingExe, "-n 20 127.0.0.1", Path.GetTempPath(), out eA);
                    bool okB = rtB.StartRaw(pingExe, "-n 20 127.0.0.1", Path.GetTempPath(), out eB);
                    Check("实例 A 启动", okA, eA ?? "");
                    Check("实例 B 启动", okB, eB ?? "");
                    System.Threading.Thread.Sleep(1200);
                    Check("A 仍在运行", rtA.Running);
                    Check("B 仍在运行", rtB.Running);
                    var sa = rtA.Sample();
                    var sb = rtB.Sample();
                    Check("两个进程 PID 不同", sa != null && sb != null && sa.Pid != sb.Pid,
                        (sa != null ? sa.Pid : 0) + " vs " + (sb != null ? sb.Pid : 0));
                    Check("两个进程同时存活", (sa != null) && (sb != null));

                    rtA.KillTree();
                    System.Threading.Thread.Sleep(700);
                    Check("A 已停止", !rtA.Running);
                    Check("停 A 后 B 仍运行", rtB.Running);
                    rtB.KillTree();
                    System.Threading.Thread.Sleep(500);
                    Check("B 也已停止", !rtB.Running);
                }
                catch (Exception ex) { Check("多实例并发整体", false, ex.Message); }
                _log.AppendLine("[18] 主题热切换");
                try
                {
                    var wasDark = Theme.IsDark;
                    var darkCard = Theme.C(1);
                    var darkText = Theme.C(5);

                    Theme.IsDark = false;
                    var lightCard = Theme.C(1);
                    var lightText = Theme.C(5);
                    Check("深浅色板确实不同", darkCard != lightCard && darkText != lightText,
                        darkCard + " vs " + lightCard);

                    Theme.IsDark = wasDark;

                    // 在真实窗口上执行切换，验证不抛异常且确实有控件被改色
                    if (App.Win != null)
                    {
                        int changed = ThemeSwitcher.Apply(App.Win, false);
                        App.Win.UpdateLayout();
                        Check("切换到浅色不抛异常", Theme.IsDark == false);
                        Check("浅色下有控件被改色", changed > 0, changed + " 处");

                        int changedBack = ThemeSwitcher.Apply(App.Win, true);
                        App.Win.UpdateLayout();
                        Check("切回深色不抛异常", Theme.IsDark == true);
                        Check("深色下也有控件被改色", changedBack > 0, changedBack + " 处");
                        Check("切回后色板恢复", Theme.C(1) == darkCard);
                    }
                    else
                    {
                        Skip("窗口级主题切换", "无窗口实例");
                    }
                    Theme.IsDark = wasDark;

                    var borders = new List<Border>(ThemeSwitcher.FindAll<Border>(win));
                    Check("可视树遍历可找到 Border", borders.Count > 0, borders.Count + " 个");
                }
                catch (Exception ex) { Check("主题热切换整体", false, ex.Message); }

                _log.AppendLine("[19] 控制台过滤器");
                try
                {
                    var cv = new ConsoleView();
                    cv.Append("Starting server on 0.14.3", false);
                    cv.Append("This is a normal line", false);
                    cv.Append("ERROR: something failed", false);
                    int hitErr = cv.ApplyFilter("error");
                    Check("过滤命中大小写不敏感", hitErr >= 1, "命中 " + hitErr + " 行");
                    int hitNone = cv.ApplyFilter("不存在的关键字xyz");
                    Check("无命中返回 0", hitNone == 0, hitNone.ToString());
                    cv.ClearFilter();
                    int hitAll = cv.ApplyFilter("");
                    Check("空关键字显示全部", hitAll == 3, hitAll + " 行");
                }
                catch (Exception ex) { Check("控制台过滤器整体", false, ex.Message); }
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

        /// <summary>取可视树里第一个带 SolidColorBrush 背景的 Border，用于验证换肤确实改了颜色。</summary>
        static string FindFirstBorderBackground(DependencyObject root)
        {
            foreach (var b in ThemeSwitcher.FindAll<Border>(root))
            {
                var sb = b.Background as SolidColorBrush;
                if (sb != null) return sb.Color.ToString();
            }
            return "(none)";
        }

        static int CountVisuals(DependencyObject root)        {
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
