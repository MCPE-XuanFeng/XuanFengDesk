using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace XuanFengDesk
{
    public class ServerLayout
    {
        public string Dir;
        public string Kind = "";   // 由扫描结果决定；识别不出时保持为空（曾默认为 pocketmine，导致空目录被误判）
        public string Entry = "";            // 相对路径
        public string PhpExe = "";
        public string JavaExe = "";
        public string Motd = "";
        public int Port = 19132;
        public int MaxPlayers = 0;
        public int Gamemode = -1;
        public bool EntryFound;
        public List<string> PhpCandidates = new List<string>();
        public List<string> Plugins = new List<string>();
        public List<string> Worlds = new List<string>();
        public PeDiagnostic PhpDiag;
        public string LaunchProbe = "";
        public readonly List<string> Warnings = new List<string>();
        public readonly List<string> Notes = new List<string>();

        public string EntryFull { get { return Entry.Length == 0 ? "" : Path.Combine(Dir, Entry.Replace('/', Path.DirectorySeparatorChar)); } }
    }

    /// <summary>
    /// 服务端目录的发现与解析（对应 XuanFeng 的 ServerUtils.findServerEntry / findNukkitJar 逻辑，
    /// 但按 Windows 目录习惯重写：优先识别 0.14.x 开服包这种 bin\php + *.phar 布局）。
    /// </summary>
    public static class ServerScanner
    {
        static readonly string[] PhpRelatives = {
            @"bin\php\php.exe",
            @"php\php.exe",
            @"php.exe",
            @"bin\php\php-cgi.exe",
            @"runtime\php\php.exe"
        };

        public static ServerLayout Scan(string dir)
        {
            var L = new ServerLayout { Dir = dir };
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                L.Warnings.Add("目录不存在：" + dir);
                return L;
            }

            // ---- 入口：*.phar 优先（0.14.x Genisys / PocketMine-MP），其次 src\pocketmine，最后 *.jar ----
            var phars = SafeFiles(dir, "*.phar");
            string pick = null;
            foreach (var f in phars)
                if (Path.GetFileName(f).Equals("PocketMine-MP.phar", StringComparison.OrdinalIgnoreCase)) { pick = f; break; }
            if (pick == null && phars.Count > 0) pick = phars[0];
            if (pick != null)
            {
                L.Kind = "pocketmine";
                L.Entry = Rel(L.Dir, pick);
                L.EntryFound = true;
            }
            else if (File.Exists(Path.Combine(dir, @"src\pocketmine\PocketMine.php")))
            {
                L.Kind = "pocketmine";
                L.Entry = "src/pocketmine/PocketMine.php";
                L.EntryFound = true;
                L.Notes.Add("检测到源码目录入口 src\\pocketmine\\PocketMine.php（无 phar）");
            }
            else
            {
                var jars = SafeFiles(dir, "*.jar");
                string jpick = null;
                foreach (var f in jars)
                    if (Path.GetFileName(f).Equals("nukkit.jar", StringComparison.OrdinalIgnoreCase)) { jpick = f; break; }
                if (jpick == null && jars.Count > 0) jpick = jars[0];
                if (jpick != null)
                {
                    L.Kind = "nukkit";
                    L.Entry = Rel(L.Dir, jpick);
                    L.EntryFound = true;
                }
            }

            // ---- PHP 解释器 ----
            foreach (var rel in PhpRelatives)
            {
                var p = Path.Combine(dir, rel);
                if (File.Exists(p)) L.PhpCandidates.Add(p);
            }
            if (L.PhpCandidates.Count > 0) L.PhpExe = L.PhpCandidates[0];

            // ---- Java ----
            L.JavaExe = FindJava(dir);

            if (L.Kind == "pocketmine")
            {
                ResolveMotd(L);
                ResolveProperties(L);
                if (L.PhpExe != null) L.PhpDiag = PeInspector.Inspect(L.PhpExe);
                else L.Warnings.Add(@"未找到 PHP 解释器（期望 bin\php\php.exe），PocketMine 无法启动");
                if (L.PhpDiag != null && L.PhpDiag.Missing.Count > 0)
                {
                    foreach (var m in L.PhpDiag.Missing)
                        L.Warnings.Add("PHP 依赖缺失：" + m.Module + " — " + m.Hint);
                }
                // 运行期复核：静态导入表只是“声明”，真实结论看加载器退出码。
                // 只在“静态分析认为有问题”时才真跑一次，避免每次扫描都拉起进程。
                if (L.PhpExe != null && L.PhpDiag != null && L.PhpDiag.Missing.Count > 0)
                {
                    L.LaunchProbe = PeInspector.ProbeLaunch(L.PhpExe, Path.GetDirectoryName(L.PhpExe));
                    L.PhpDiag.LaunchVerdict = L.LaunchProbe;
                }
            }
            else if (L.Kind == "nukkit")
            {
                if (L.JavaExe == null) L.Warnings.Add("Nukkit 需要 Java 运行时，未在 PATH / 常见安装目录中找到 java.exe");
            }
            else
            {
                L.Warnings.Add("未在目录中找到 PocketMine(*.phar) 或 Nukkit(*.jar) 入口");
                // 空目录是新手最常见的起点，给出可执行的下一步而不是干巴巴的“未找到”
                bool hasAnyFile = false;
                try { hasAnyFile = Directory.GetFiles(dir).Length > 0 || Directory.GetDirectories(dir).Length > 0; }
                catch { }
                if (!hasAnyFile)
                    L.Notes.Add("这是空目录。把开服包里的 PocketMine-MP.phar 与 bin\\ 一起拷进来后点「重新扫描」。");
                else
                    L.Notes.Add("目录里有文件但没有 .phar/.jar。若服务端在子文件夹里，请选择更深一层的目录。");
            }

            // ---- 插件 / 世界 ----
            var pdir = Path.Combine(dir, "plugins");
            if (Directory.Exists(pdir))
                foreach (var f in SafeFiles(pdir)) L.Plugins.Add(Path.GetFileName(f));
            var wdir = Path.Combine(dir, "worlds");
            if (Directory.Exists(wdir))
                foreach (var d in SafeDirs(wdir)) L.Worlds.Add(Path.GetFileName(d));

            return L;
        }

        static void ResolveMotd(ServerLayout L)
        {
            // server.properties
            var props = Path.Combine(L.Dir, "server.properties");
            if (File.Exists(props))
            {
                foreach (var line in SafeReadLines(props))
                {
                    var s = line.Trim();
                    if (s.StartsWith("#") || s.IndexOf('=') < 0) continue;
                    var kv = s.Split(new[] { '=' }, 2);
                    var k = kv[0].Trim(); var v = kv[1].Trim();
                    if (k.Equals("motd", StringComparison.OrdinalIgnoreCase)) L.Motd = v;
                    else if (k.Equals("server-port", StringComparison.OrdinalIgnoreCase)) { int p; if (int.TryParse(v, out p)) L.Port = p; }
                    else if (k.Equals("max-players", StringComparison.OrdinalIgnoreCase)) { int p; if (int.TryParse(v, out p)) L.MaxPlayers = p; }
                    else if (k.Equals("gamemode", StringComparison.OrdinalIgnoreCase)) { int p; if (int.TryParse(v, out p)) L.Gamemode = p; }
                }
            }
            if (L.Motd.Length == 0)
            {
                // pocketmine.yml 里的 motd 字段
                foreach (var f in new[] { "pocketmine.yml", "genisys.yml" })
                {
                    var p = Path.Combine(L.Dir, f);
                    if (!File.Exists(p)) continue;
                    foreach (var line in SafeReadLines(p))
                    {
                        var m = Regex.Match(line, @"^\s*motd\s*:\s*(.+)$");
                        if (m.Success) { L.Motd = m.Groups[1].Value.Trim().Trim('"', '\''); break; }
                    }
                    if (L.Motd.Length > 0) break;
                }
            }
        }

        static void ResolveProperties(ServerLayout L) { /* 预留给 /stats 与 TPS 解析 */ }

        /// <summary>对应的 java 解析顺序：实例配置 → 程序目录 → PATH → JAVA_HOME → 常见安装位置。</summary>
        public static string FindJava(string dir)
        {
            try
            {
                if (dir != null)
                {
                    var local = Path.Combine(dir, "java.exe");
                    if (File.Exists(local)) return local;
                    var localBin = Path.Combine(dir, @"java\bin\java.exe");
                    if (File.Exists(localBin)) return localBin;
                }
                var onPath = Which("java.exe");
                if (onPath != null) return onPath;
                var jh = Environment.GetEnvironmentVariable("JAVA_HOME");
                if (!string.IsNullOrEmpty(jh))
                {
                    var p = Path.Combine(jh, @"bin\java.exe");
                    if (File.Exists(p)) return p;
                }
                var roots = new[] {
                    @"C:\Program Files\Java", @"C:\Program Files (x86)\Java",
                    @"C:\Program Files\Eclipse Adoptium", @"C:\Program Files\Zulu",
                    @"C:\Program Files\Microsoft\jdk", @"C:\Program Files\Amazon Corretto"
                };
                foreach (var r in roots)
                {
                    if (!Directory.Exists(r)) continue;
                    var kids = new List<string>(SafeDirs(r));
                    kids.Sort();
                    kids.Reverse();
                    foreach (var k in kids)
                    {
                        var p = Path.Combine(k, @"bin\java.exe");
                        if (File.Exists(p)) return p;
                    }
                }
            }
            catch { }
            return null;
        }

        public static string Which(string exe)
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var seg in path.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(seg)) continue;
                try
                {
                    var p = Path.Combine(seg.Trim('"'), exe);
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        static string Rel(string root, string full)
        {
            try { return full.Substring(root.TrimEnd('\\').Length).TrimStart('\\').Replace('\\', '/'); }
            catch { return full; }
        }

        static List<string> SafeFiles(string dir, string pattern = null)
        {
            var l = new List<string>();
            try
            {
                var arr = pattern == null ? Directory.GetFiles(dir) : Directory.GetFiles(dir, pattern);
                l.AddRange(arr);
                l.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch { }
            return l;
        }

        static List<string> SafeDirs(string dir)
        {
            var l = new List<string>();
            try { l.AddRange(Directory.GetDirectories(dir)); l.Sort(StringComparer.OrdinalIgnoreCase); } catch { }
            return l;
        }

        static IEnumerable<string> SafeReadLines(string path)
        {
            string[] lines = new string[0];
            try { lines = File.ReadAllLines(path, DetectEncoding(path)); } catch { }
            return lines;
        }

        /// <summary>0.14 时代的中文配置多为 GBK，自动判别以免 motd 变乱码。</summary>
        public static Encoding DetectEncoding(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var buf = new byte[Math.Min(8192, (int)Math.Min(fs.Length, 8192))];
                    int n = fs.Read(buf, 0, buf.Length);
                    if (n >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF) return new UTF8Encoding(true);
                    int utf8Ok = 0, i = 0;
                    while (i < n)
                    {
                        byte b = buf[i];
                        if (b < 0x80) { i++; utf8Ok++; continue; }
                        int len = (b & 0xE0) == 0xC0 ? 2 : (b & 0xF0) == 0xE0 ? 3 : (b & 0xF8) == 0xF0 ? 4 : 0;
                        if (len == 0 || i + len > n) return Encoding.GetEncoding("GBK");
                        bool ok = true;
                        for (int k = 1; k < len; k++) if ((buf[i + k] & 0xC0) != 0x80) { ok = false; break; }
                        if (!ok) return Encoding.GetEncoding("GBK");
                        i += len; utf8Ok++;
                    }
                    if (utf8Ok > 0) return new UTF8Encoding(false);
                }
            }
            catch { }
            return Encoding.GetEncoding("GBK");
        }
    }

    public class ProcessStat
    {
        public int Pid;
        public string Name = "";
        public long MemoryMb;
        public double CpuPercent;
        public TimeSpan CpuTime;
        public DateTime StartTime;
    }

    /// <summary>服务器进程托管：启动 / 停止 / 发命令 / CPU·内存采样 / 端口探测。</summary>
    public class ServerRuntime
    {
        public Process Proc { get; private set; }
        public string InstanceId = "";
        public bool Running { get { try { return Proc != null && !Proc.HasExited; } catch { return false; } } }
        public DateTime StartedAt = DateTime.MinValue;
        public event Action<string> OutputLine;
        public event Action<int> Exited;

        readonly StringBuilder _errBuf = new StringBuilder();
        static readonly Regex AnsiRe = new Regex(@"\x1B\[[0-9;?]*[ -/]*[@-~]|\x1B\][^\x07]*\x07|\x1B[@-Z\\-_]", RegexOptions.Compiled);

        public List<string> BuildArgs(InstanceConfig inst, ServerLayout layout)
        {
            var list = new List<string>();
            if (layout.Kind == "nukkit")
            {
                var java = inst.JavaPath;
                if (string.IsNullOrEmpty(java) || !File.Exists(java)) java = layout.JavaExe;
                list.Add(java);
                foreach (var a in (inst.JavaArgs ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    list.Add(a);
                list.Add("-jar");
                list.Add(layout.EntryFull);
            }
            else
            {
                var php = inst.PhpPath;
                if (string.IsNullOrEmpty(php) || !File.Exists(php)) php = layout.PhpExe;
                list.Add(php);
                var ini = Path.Combine(layout.Dir, @"bin\php\php.ini");
                if (File.Exists(ini)) { list.Add("-c"); list.Add(ini); }
                list.Add(layout.EntryFull);
                if (App.Conf.AnsiConsole) list.Add("--enable-ansi");
            }
            if (!string.IsNullOrEmpty(inst.LaunchArgs))
                foreach (var a in inst.LaunchArgs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    list.Add(a);
            return list;
        }

        public bool Start(InstanceConfig inst, ServerLayout layout, out string error)
        {
            error = null;
            if (Running) { error = "实例已在运行"; return false; }
            if (!layout.EntryFound) { error = "未找到服务端入口文件"; return false; }

            var argv = BuildArgs(inst, layout);
            if (argv.Count == 0 || string.IsNullOrEmpty(argv[0]) || !File.Exists(argv[0]))
            {
                error = layout.Kind == "nukkit" ? "Java 运行时不可用" : "PHP 解释器不可用";
                return false;
            }

            var psi = new ProcessStartInfo(argv[0]);
            for (int i = 1; i < argv.Count; i++) psi.Arguments += Quote(argv[i]) + " ";
            psi.WorkingDirectory = layout.Dir;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = true;
            psi.CreateNoWindow = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            // 让 PHP 的临时目录落在实例目录里，避免 0.14 + Windows 权限问题
            var tmp = Path.Combine(layout.Dir, "tmp");
            try { Directory.CreateDirectory(tmp); } catch { }
            psi.EnvironmentVariables["TMPDIR"] = tmp;
            psi.EnvironmentVariables["TMP"] = tmp;
            psi.EnvironmentVariables["TEMP"] = tmp;

            try
            {
                Proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                Proc.OutputDataReceived += (s, e) => { if (e.Data != null) Emit(e.Data); };
                Proc.ErrorDataReceived += (s, e) => { if (e.Data != null) { _errBuf.AppendLine(e.Data); Emit(e.Data, true); } };
                Proc.Exited += (s, e) =>
                {
                    int code = -1;
                    try { code = Proc.ExitCode; } catch { }
                    var h = Exited; if (h != null) h(code);
                };
                if (!Proc.Start()) { error = "进程未能启动"; return false; }
                Proc.BeginOutputReadLine();
                Proc.BeginErrorReadLine();
                StartedAt = DateTime.Now;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public string LastError { get { return _errBuf.ToString(); } }

        /// <summary>
        /// 直接以给定可执行文件与参数启动，不走 PocketMine/Nukkit 的固定拼装。
        /// 两个用途：
        ///   1) 自测里验证多实例并行（不依赖 PHP 运行库是否可用）；
        ///   2) 「高级」里的自定义启动命令——用户想用特定 java 或包装脚本时可直接指定。
        /// </summary>
        public bool StartRaw(string exe, string arguments, string workDir, out string error)
        {
            error = null;
            if (Running) { error = "已在运行"; return false; }
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) { error = "可执行文件不存在：" + exe; return false; }

            var psi = new ProcessStartInfo(exe)
            {
                Arguments = arguments ?? "",
                WorkingDirectory = string.IsNullOrEmpty(workDir) || !Directory.Exists(workDir)
                    ? (Path.GetDirectoryName(exe) ?? ".") : workDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            try
            {
                Proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                Proc.OutputDataReceived += (s, e) => { if (e.Data != null) Emit(e.Data); };
                Proc.ErrorDataReceived += (s, e) => { if (e.Data != null) { _errBuf.AppendLine(e.Data); Emit(e.Data, true); } };
                Proc.Exited += (s, e) =>
                {
                    int code = -1;
                    try { code = Proc.ExitCode; } catch { }
                    var h = Exited; if (h != null) h(code);
                };
                if (!Proc.Start()) { error = "进程未能启动"; return false; }
                Proc.BeginOutputReadLine();
                Proc.BeginErrorReadLine();
                StartedAt = DateTime.Now;
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public void Send(string cmd)
        {
            if (!Running) return;
            try
            {
                Proc.StandardInput.WriteLine(cmd);
                Proc.StandardInput.Flush();
            }
            catch (Exception ex) { Emit("发送命令失败：" + ex.Message, true); }
        }

        public void Stop(int graceMs = 6000)
        {
            if (!Running) return;
            try
            {
                Send("stop");
                if (Proc.WaitForExit(graceMs)) return;
            }
            catch { }
            try { Proc.Kill(); } catch { }
        }

        public void KillTree()
        {
            try
            {
                if (Proc == null) return;
                var pid = Proc.Id;
                Proc.Kill();
                // PHP pthreads 会起子进程，一并清理
                try
                {
                    var psi = new ProcessStartInfo("taskkill", "/F /T /PID " + pid)
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    Process.Start(psi);
                }
                catch { }
            }
            catch { }
        }

        public ProcessStat Sample()
        {
            try
            {
                if (Proc == null) return null;
                Proc.Refresh();
                if (Proc.HasExited) return null;
                var s = new ProcessStat
                {
                    Pid = Proc.Id,
                    Name = Proc.ProcessName,
                    MemoryMb = Proc.WorkingSet64 / (1024 * 1024),
                    CpuTime = Proc.TotalProcessorTime,
                    StartTime = StartedAt
                };
                return s;
            }
            catch { return null; }
        }

        /// <summary>UDP 端口探测：0.14 (19132/udp) 是否被占用（本机实例自身也会占用，故仅作展示）。</summary>
        public static bool UdpPortBusy(int port)
        {
            try
            {
                using (var c = new System.Net.Sockets.UdpClient(port)) return false;
            }
            catch { return true; }
        }

        void Emit(string line, bool isErr = false)
        {
            line = AnsiRe.Replace(line, "").Replace("\u0007", "");
            var h = OutputLine;
            if (h != null) h(line);
        }

        static string Quote(string a)
        {
            if (a.IndexOf(' ') < 0 && a.IndexOf('"') < 0) return a;
            return "\"" + a.Replace("\"", "\\\"") + "\"";
        }
    }
}
