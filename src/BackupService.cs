using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace XuanFengDesk
{
    public class BackupInfo
    {
        public string Path;
        public string FileName;
        public long SizeBytes;
        public DateTime Created;
        public string InstanceName;
        public string Note;
        public int EntryCount;

        public string SizeText
        {
            get
            {
                if (SizeBytes < 1024) return SizeBytes + " B";
                if (SizeBytes < 1024 * 1024) return (SizeBytes / 1024.0).ToString("0.0") + " KB";
                if (SizeBytes < 1024L * 1024 * 1024) return (SizeBytes / 1024.0 / 1024).ToString("0.0") + " MB";
                return (SizeBytes / 1024.0 / 1024 / 1024).ToString("0.00") + " GB";
            }
        }
    }

    /// <summary>
    /// 实例备份 / 还原。
    /// 打包时跳过 tmp、crashdumps、logs 等易变目录，以及超大二进制（phar/jar/exe/dll）
    /// —— 服务端内核重下即可，真正值得备份的是配置、插件、世界存档。
    /// </summary>
    public static class BackupService
    {
        // 默认排除：临时与缓存
        static readonly string[] SkipDirs = { "tmp", "crashdumps", "logs", "cache", ".git" };

        public static string BackupRoot
        {
            get
            {
                var p = System.IO.Path.Combine(ConfigStore.AppDataDir, "backups");
                Directory.CreateDirectory(p);
                return p;
            }
        }

        public static string SuggestName(InstanceConfig inst)
        {
            var safe = Sanitize(inst.Name);
            return safe + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        }

        static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "instance";
            foreach (var c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim();
        }

        /// <summary>
        /// 创建备份，返回 zip 路径。includeBinaries=false 时跳过 phar/jar/exe/dll。
        /// progress 回调 (已处理文件数, 当前文件名)。
        /// </summary>
        public static string Create(InstanceConfig inst, bool includeBinaries, bool includeWorlds,
                                    Action<int, string> progress, out string error)
        {
            error = null;
            if (inst == null) { error = "实例为空"; return null; }
            if (!Directory.Exists(inst.Dir)) { error = "实例目录不存在"; return null; }

            var name = SuggestName(inst);
            var zipPath = System.IO.Path.Combine(BackupRoot, name + ".zip");
            int n = 1;
            while (File.Exists(zipPath)) { zipPath = System.IO.Path.Combine(BackupRoot, name + "_" + (++n) + ".zip"); }

            try
            {
                using (var fs = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    int count = 0;
                    var root = inst.Dir.TrimEnd('\\');
                    foreach (var file in EnumerateFiles(root, includeBinaries, includeWorlds))
                    {
                        var rel = file.Substring(root.Length).TrimStart('\\').Replace('\\', '/');
                        try
                        {
                            var entry = zip.CreateEntry(rel, CompressionLevel.Optimal);
                            entry.LastWriteTime = File.GetLastWriteTime(file);
                            using (var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            using (var dst = entry.Open())
                                src.CopyTo(dst, 81920);
                            count++;
                            if (progress != null && (count % 20 == 0)) progress(count, rel);
                        }
                        catch
                        {
                            // 单个文件被占用/无权限时跳过，不中断整包
                        }
                    }
                    // 附一份元信息，还原时能看清来源
                    var meta = zip.CreateEntry(".xuanfeng-backup.txt", CompressionLevel.Optimal);
                    using (var w = new StreamWriter(meta.Open(), new UTF8Encoding(false)))
                    {
                        w.WriteLine("玄风桌面版 备份");
                        w.WriteLine("实例名称: " + inst.Name);
                        w.WriteLine("实例类型: " + inst.Kind);
                        w.WriteLine("原始路径: " + inst.Dir);
                        w.WriteLine("备份时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                        w.WriteLine("包含二进制: " + (includeBinaries ? "是" : "否"));
                        w.WriteLine("包含世界存档: " + (includeWorlds ? "是" : "否"));
                        w.WriteLine("文件数量: " + count);
                    }
                    if (progress != null) progress(count, "完成");
                }
                return zipPath;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                return null;
            }
        }

        static IEnumerable<string> EnumerateFiles(string root, bool includeBinaries, bool includeWorlds)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var dir = stack.Pop();
                string[] subdirs;
                string[] files;
                try
                {
                    subdirs = Directory.GetDirectories(dir);
                    files = Directory.GetFiles(dir);
                }
                catch { continue; }

                foreach (var f in files)
                {
                    if (!includeBinaries && IsBinary(f)) continue;
                    yield return f;
                }
                foreach (var d in subdirs)
                {
                    var leaf = System.IO.Path.GetFileName(d).ToLowerInvariant();
                    bool skip = false;
                    foreach (var s in SkipDirs) if (leaf == s) { skip = true; break; }
                    if (skip) continue;
                    if (!includeWorlds && leaf == "worlds") continue;
                    stack.Push(d);
                }
            }
        }

        static bool IsBinary(string path)
        {
            var e = System.IO.Path.GetExtension(path).ToLowerInvariant();
            return e == ".phar" || e == ".jar" || e == ".exe" || e == ".dll" || e == ".so";
        }

        public static List<BackupInfo> List()
        {
            var list = new List<BackupInfo>();
            try
            {
                foreach (var f in Directory.GetFiles(BackupRoot, "*.zip"))
                {
                    var fi = new FileInfo(f);
                    var info = new BackupInfo
                    {
                        Path = f,
                        FileName = fi.Name,
                        SizeBytes = fi.Length,
                        Created = fi.LastWriteTime,
                        InstanceName = fi.Name
                    };
                    // 从元信息里读实例名
                    try
                    {
                        using (var zip = ZipFile.OpenRead(f))
                        {
                            info.EntryCount = zip.Entries.Count;
                            var meta = zip.GetEntry(".xuanfeng-backup.txt");
                            if (meta != null)
                            {
                                using (var r = new StreamReader(meta.Open(), Encoding.UTF8))
                                {
                                    string line;
                                    while ((line = r.ReadLine()) != null)
                                    {
                                        if (line.StartsWith("实例名称: ")) info.InstanceName = line.Substring(6).Trim();
                                        else if (line.StartsWith("备份时间: ")) info.Note = line.Substring(6).Trim();
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                    list.Add(info);
                }
                list.Sort((a, b) => b.Created.CompareTo(a.Created));
            }
            catch { }
            return list;
        }

        /// <summary>
        /// 还原备份到目标目录。overwrite=false 时遇到同名文件跳过。
        /// 返回解压的文件数。
        /// </summary>
        public static int Restore(string zipPath, string targetDir, bool overwrite, out string error)
        {
            error = null;
            if (!File.Exists(zipPath)) { error = "备份文件不存在"; return 0; }
            if (string.IsNullOrEmpty(targetDir)) { error = "目标目录为空"; return 0; }

            int n = 0;
            try
            {
                Directory.CreateDirectory(targetDir);
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    foreach (var entry in zip.Entries)
                    {
                        if (entry.FullName.EndsWith("/")) continue;
                        if (entry.FullName == ".xuanfeng-backup.txt") continue;
                        var dest = System.IO.Path.Combine(targetDir, entry.FullName.Replace('/', '\\'));
                        var destDir = System.IO.Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
                        if (!overwrite && File.Exists(dest)) continue;
                        try
                        {
                            entry.ExtractToFile(dest, true);
                            n++;
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { error = ex.Message; }
            return n;
        }

        public static void Delete(string zipPath)
        {
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
        }
    }
}
