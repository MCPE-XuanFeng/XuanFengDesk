using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace XuanFengDesk
{
    /// <summary>单个服务器实例（一次开服）的持久化配置。</summary>
    public class InstanceConfig
    {
        public string Id = "";
        public string Name = "新实例";
        public string Kind = "pocketmine";       // pocketmine | nukkit
        public string Dir = "";                  // 服务器根目录（绝对路径）
        public string Entry = "";                // 相对根目录的入口：PocketMine-MP.phar / nukkit.jar
        public string PhpPath = "";              // PHP 解释器绝对路径
        public string JavaPath = "";             // java 绝对路径
        public int AutoRestart = 0;              // 0=关 1=崩溃后重启
        public string LaunchArgs = "";
        public string JavaArgs = "-Xms512M -Xmx1G";
        public string CreatedAt = "";
        public string Note = "";
        public string Motd = "";
        public int Port = 19132;
        public int TotalRuns = 0;
        public string LastRunAt = "";
        public string Group = "";                // 实例分组（空 = 未分组）
        public int AutoBackupHours = 0;          // 0 = 关闭；否则每 N 小时自动备份一次
        public int KeepBackups = 10;             // 每组实例保留的备份份数
        public bool BackupIncludeWorlds = true;  // 定时备份是否包含世界存档
        public string LastBackupAt = "";
        public string Tags = "";                 // 逗号分隔的标签
    }

    /// <summary>应用级设置。</summary>
    public class AppConfig
    {
        public bool Dark = true;
        public string Accent = "#4C8BF5";
        public bool Acrylic = true;
        public bool AnsiConsole = true;
        public bool AutoScroll = true;
        public string LastInstance = "";
        public List<InstanceConfig> Instances = new List<InstanceConfig>();
        public string InstancesRoot = "";
        public bool ConfirmDestructive = true;
        public int LogBufferLines = 20000;
        public bool ShowLineNumbers = true;
        public bool ShowWelcome = true;
    }

    /// <summary>
    /// 极简 JSON 读写：本机无 NuGet/无 dotnet SDK，无法引用 System.Text.Json，
    /// 因此内置一个只覆盖本项目配置结构的解析器（对象/数组/字符串/数字/布尔/null）。
    /// </summary>
    public static class MiniJson
    {
        // ---------- 写 ----------
        public static string Write(object o, int indent = 0)
        {
            var sb = new StringBuilder();
            WriteValue(sb, o, indent);
            return sb.ToString();
        }

        static void Pad(StringBuilder sb, int n) { sb.Append(' ', n); }

        static void WriteValue(StringBuilder sb, object v, int indent)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is string) { WriteStr(sb, (string)v); return; }
            if (v is bool) { sb.Append(((bool)v) ? "true" : "false"); return; }
            if (v is int || v is long) { sb.Append(Convert.ToInt64(v).ToString(System.Globalization.CultureInfo.InvariantCulture)); return; }
            if (v is double || v is float) { sb.Append(Convert.ToDouble(v).ToString("R", System.Globalization.CultureInfo.InvariantCulture)); return; }

            var dict = v as IList<KeyValuePair<string, object>>;
            if (dict != null)
            {
                if (dict.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\r\n");
                for (int i = 0; i < dict.Count; i++)
                {
                    Pad(sb, indent + 2); WriteStr(sb, dict[i].Key); sb.Append(": ");
                    WriteValue(sb, dict[i].Value, indent + 2);
                    if (i < dict.Count - 1) sb.Append(',');
                    sb.Append("\r\n");
                }
                Pad(sb, indent); sb.Append('}');
                return;
            }
            var list = v as System.Collections.IEnumerable;
            if (list != null)
            {
                var items = new List<object>();
                foreach (var it in list) items.Add(it);
                if (items.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\r\n");
                for (int i = 0; i < items.Count; i++)
                {
                    Pad(sb, indent + 2);
                    WriteValue(sb, items[i], indent + 2);
                    if (i < items.Count - 1) sb.Append(',');
                    sb.Append("\r\n");
                }
                Pad(sb, indent); sb.Append(']');
                return;
            }
            WriteStr(sb, v.ToString());
        }

        static void WriteStr(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public static List<KeyValuePair<string, object>> Obj(params object[] kv)
        {
            var l = new List<KeyValuePair<string, object>>();
            for (int i = 0; i + 1 < kv.Length; i += 2)
                l.Add(new KeyValuePair<string, object>((string)kv[i], kv[i + 1]));
            return l;
        }

        // ---------- 读 ----------
        public static object Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            try
            {
                int i = 0;
                return ParseValue(s, ref i);
            }
            catch
            {
                // 配置被手工改坏时不抛异常，交由上层回退到默认值
                return null;
            }
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't') { i = Math.Min(s.Length, i + 4); return true; }
            if (c == 'f') { i = Math.Min(s.Length, i + 5); return false; }
            if (c == 'n') { i = Math.Min(s.Length, i + 4); return null; }
            return ParseNumber(s, ref i);
        }

        static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == '}') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                string k = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                object v = ParseValue(s, ref i);
                d[k] = v;
            }
            return d;
        }

        static List<object> ParseArray(string s, ref int i)
        {
            var l = new List<object>();
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == ']') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                l.Add(ParseValue(s, ref i));
            }
            return l;
        }

        static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // opening quote
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 4 <= s.Length)
                            {
                                sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                                i += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static object ParseNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            string t = s.Substring(start, i - start);
            long lv; if (long.TryParse(t, out lv)) return lv;
            double dv; if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dv)) return dv;
            return 0L;
        }

        // 取值辅助
        public static string Str(Dictionary<string, object> d, string k, string def = "")
        {
            object v; if (d != null && d.TryGetValue(k, out v) && v != null) return v.ToString();
            return def;
        }
        public static bool Bool(Dictionary<string, object> d, string k, bool def = false)
        {
            object v; if (d != null && d.TryGetValue(k, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                bool b; if (bool.TryParse(v.ToString(), out b)) return b;
            }
            return def;
        }
        public static int Int(Dictionary<string, object> d, string k, int def = 0)
        {
            object v; if (d != null && d.TryGetValue(k, out v) && v != null)
            {
                int n; if (int.TryParse(v.ToString(), out n)) return n;
            }
            return def;
        }
        public static List<object> Arr(Dictionary<string, object> d, string k)
        {
            object v; if (d != null && d.TryGetValue(k, out v)) return v as List<object>;
            return null;
        }
        public static Dictionary<string, object> AsObj(object v) { return v as Dictionary<string, object>; }
    }

    public static class ConfigStore
    {
        static readonly object _gate = new object();
        static string _resolved;

        /// <summary>
        /// 配置根目录：优先“程序目录\data”（绿色版，随 exe 走，便于拷贝分发）；
        /// 程序目录不可写时（如放在 Program Files）回退到 %APPDATA%\XuanFengDesk。
        /// </summary>
        public static string AppDataDir
        {
            get
            {
                lock (_gate)
                {
                    if (_resolved != null) return _resolved;
                    var exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                    var portable = Path.Combine(exeDir ?? ".", "data");
                    if (TryEnsure(portable)) { _resolved = portable; return _resolved; }
                    var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XuanFengDesk");
                    if (TryEnsure(roaming)) { _resolved = roaming; return _resolved; }
                    var temp = Path.Combine(Path.GetTempPath(), "XuanFengDesk");
                    Directory.CreateDirectory(temp);
                    _resolved = temp;
                    return _resolved;
                }
            }
        }

        static bool TryEnsure(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".write-test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        public static string ConfigPath { get { return Path.Combine(AppDataDir, "config.json"); } }

        public static AppConfig Load()
        {
            lock (_gate)
            {
                try
                {
                    if (File.Exists(ConfigPath))
                    {
                        var cfg = FromJson(File.ReadAllText(ConfigPath, Encoding.UTF8));
                        Directory.CreateDirectory(cfg.InstancesRoot);
                        return cfg;
                    }
                }
                catch { }
                var fresh = new AppConfig();
                fresh.InstancesRoot = Path.Combine(AppDataDir, "instances");
                Directory.CreateDirectory(fresh.InstancesRoot);
                return fresh;
            }
        }

        public static void Save(AppConfig c)
        {
            lock (_gate)
            {
                try
                {
                    Directory.CreateDirectory(AppDataDir);
                    var tmp = ConfigPath + ".tmp";
                    File.WriteAllText(tmp, ToJson(c), new UTF8Encoding(false));
                    if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
                    File.Move(tmp, ConfigPath);
                }
                catch { }
            }
        }

        public static string ToJson(AppConfig c)
        {
            var arr = new List<object>();
            foreach (var i in c.Instances)
            {
                arr.Add(MiniJson.Obj(
                    "id", i.Id, "name", i.Name, "kind", i.Kind, "dir", i.Dir, "entry", i.Entry,
                    "phpPath", i.PhpPath, "javaPath", i.JavaPath, "autoRestart", i.AutoRestart,
                    "launchArgs", i.LaunchArgs, "javaArgs", i.JavaArgs, "createdAt", i.CreatedAt,
                    "note", i.Note, "motd", i.Motd, "port", i.Port, "totalRuns", i.TotalRuns,
                    "lastRunAt", i.LastRunAt, "group", i.Group, "tags", i.Tags,
                    "autoBackupHours", i.AutoBackupHours, "keepBackups", i.KeepBackups,
                    "backupIncludeWorlds", i.BackupIncludeWorlds, "lastBackupAt", i.LastBackupAt));
            }
            return MiniJson.Write(MiniJson.Obj(
                "dark", c.Dark, "accent", c.Accent, "acrylic", c.Acrylic, "ansiConsole", c.AnsiConsole,
                "autoScroll", c.AutoScroll, "lastInstance", c.LastInstance, "instancesRoot", c.InstancesRoot,
                "confirmDestructive", c.ConfirmDestructive, "logBufferLines", c.LogBufferLines,
                "showLineNumbers", c.ShowLineNumbers, "showWelcome", c.ShowWelcome,
                "instances", arr));
        }

        public static AppConfig FromJson(string json)
        {
            var c = new AppConfig();
            c.InstancesRoot = Path.Combine(AppDataDir, "instances");
            var root = MiniJson.AsObj(MiniJson.Parse(json));
            if (root == null) return c;
            c.Dark = MiniJson.Bool(root, "dark", true);
            c.Accent = MiniJson.Str(root, "accent", "#4C8BF5");
            c.Acrylic = MiniJson.Bool(root, "acrylic", true);
            c.AnsiConsole = MiniJson.Bool(root, "ansiConsole", true);
            c.AutoScroll = MiniJson.Bool(root, "autoScroll", true);
            c.LastInstance = MiniJson.Str(root, "lastInstance", "");
            c.InstancesRoot = MiniJson.Str(root, "instancesRoot", c.InstancesRoot);
            c.ConfirmDestructive = MiniJson.Bool(root, "confirmDestructive", true);
            c.LogBufferLines = MiniJson.Int(root, "logBufferLines", 20000);
            c.ShowLineNumbers = MiniJson.Bool(root, "showLineNumbers", true);
            c.ShowWelcome = MiniJson.Bool(root, "showWelcome", true);
            var arr = MiniJson.Arr(root, "instances");
            if (arr != null)
            {
                foreach (var o in arr)
                {
                    var d = MiniJson.AsObj(o);
                    if (d == null) continue;
                    c.Instances.Add(new InstanceConfig
                    {
                        Id = MiniJson.Str(d, "id", Guid.NewGuid().ToString("N")),
                        Name = MiniJson.Str(d, "name", "实例"),
                        Kind = MiniJson.Str(d, "kind", "pocketmine"),
                        Dir = MiniJson.Str(d, "dir", ""),
                        Entry = MiniJson.Str(d, "entry", ""),
                        PhpPath = MiniJson.Str(d, "phpPath", ""),
                        JavaPath = MiniJson.Str(d, "javaPath", ""),
                        AutoRestart = MiniJson.Int(d, "autoRestart", 0),
                        LaunchArgs = MiniJson.Str(d, "launchArgs", ""),
                        JavaArgs = MiniJson.Str(d, "javaArgs", "-Xms512M -Xmx1G"),
                        CreatedAt = MiniJson.Str(d, "createdAt", ""),
                        Note = MiniJson.Str(d, "note", ""),
                        Motd = MiniJson.Str(d, "motd", ""),
                        Port = MiniJson.Int(d, "port", 19132),
                        TotalRuns = MiniJson.Int(d, "totalRuns", 0),
                        LastRunAt = MiniJson.Str(d, "lastRunAt", ""),
                        Group = MiniJson.Str(d, "group", ""),
                        Tags = MiniJson.Str(d, "tags", ""),
                        AutoBackupHours = MiniJson.Int(d, "autoBackupHours", 0),
                        KeepBackups = MiniJson.Int(d, "keepBackups", 10),
                        BackupIncludeWorlds = MiniJson.Bool(d, "backupIncludeWorlds", true),
                        LastBackupAt = MiniJson.Str(d, "lastBackupAt", "")
                    });
                }
            }
            return c;
        }
    }
}
