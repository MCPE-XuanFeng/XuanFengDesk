using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace XuanFengDesk
{
    /// <summary>
    /// 后台调度器：定时备份。
    ///
    /// 设计要点：
    ///  - 用后台线程 + 短周期轮询（默认 60 秒），不用 DispatcherTimer，
    ///    因为备份可能耗时数秒，不应占用 UI 线程。
    ///  - 每个实例独立计时：以 LastBackupAt 为基准判断是否到期，
    ///    这样即使程序关掉几天，下次启动也能补上（不会漏，也不会连发）。
    ///  - 备份时跳过正在运行实例的世界目录？不跳——世界存档才是重点，
    ///    且 BackupService 用 FileShare.ReadWrite 打开文件，运行中也能读。
    /// </summary>
    public static class Scheduler
    {
        static Thread _thread;
        static volatile bool _stop;
        static readonly object _gate = new object();
        static DateTime _lastTick = DateTime.MinValue;

        /// <summary>备份完成回调：(实例名, 备份路径, 错误)。</summary>
        public static event Action<string, string, string> BackupCompleted;

        public static bool Running { get { return _thread != null && _thread.IsAlive; } }

        public static void Start()
        {
            lock (_gate)
            {
                if (Running) return;
                _stop = false;
                _thread = new Thread(Loop) { IsBackground = true, Name = "xf-scheduler" };
                _thread.Start();
            }
        }

        public static void Stop()
        {
            _stop = true;
            var t = _thread;
            if (t != null) { try { t.Join(1500); } catch { } }
            _thread = null;
        }

        static void Loop()
        {
            // 启动后先等 20 秒，避开程序启动时的扫描高峰
            for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(1000);

            while (!_stop)
            {
                try { Tick(); }
                catch { }
                for (int i = 0; i < 60 && !_stop; i++) Thread.Sleep(1000);
            }
        }

        static void Tick()
        {
            if (App.Conf == null) return;
            _lastTick = DateTime.Now;

            var due = new List<InstanceConfig>();
            foreach (var inst in App.Conf.Instances.ToArray())
            {
                if (inst.AutoBackupHours <= 0) continue;
                if (!Directory.Exists(inst.Dir)) continue;

                DateTime last;
                if (!DateTime.TryParse(inst.LastBackupAt, out last))
                {
                    // 从未备份过：立即排一次（但要求实例目录里确实有内容）
                    if (LooksLikeServer(inst.Dir)) due.Add(inst);
                    continue;
                }
                if ((DateTime.Now - last).TotalHours >= inst.AutoBackupHours) due.Add(inst);
            }

            foreach (var inst in due)
            {
                if (_stop) return;
                RunBackup(inst);
            }
        }

        static bool LooksLikeServer(string dir)
        {
            try
            {
                return Directory.GetFiles(dir, "*.phar").Length > 0
                    || Directory.GetFiles(dir, "*.jar").Length > 0
                    || Directory.Exists(Path.Combine(dir, "worlds"));
            }
            catch { return false; }
        }

        static void RunBackup(InstanceConfig inst)
        {
            string err;
            var path = BackupService.Create(inst, false, inst.BackupIncludeWorlds, null, out err);

            if (path != null)
            {
                inst.LastBackupAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                ConfigStore.Save(App.Conf);
                PruneOld(inst);
            }

            var h = BackupCompleted;
            if (h != null)
            {
                try { h(inst.Name, path, err); } catch { }
            }
        }

        /// <summary>按 KeepBackups 保留最近 N 份，删除更早的。</summary>
        static int PruneOld(InstanceConfig inst)
        {
            int removed = 0;
            int keep = inst.KeepBackups > 0 ? inst.KeepBackups : 10;
            try
            {
                var mine = new List<BackupInfo>();
                foreach (var b in BackupService.List())
                {
                    if (b.InstanceName == inst.Name) mine.Add(b);
                }
                // List() 已按时间倒序
                for (int i = keep; i < mine.Count; i++)
                {
                    BackupService.Delete(mine[i].Path);
                    removed++;
                }
            }
            catch { }
            return removed;
        }

        /// <summary>供 UI 显示"下次备份时间"。</summary>
        public static string NextBackupText(InstanceConfig inst)
        {
            if (inst == null || inst.AutoBackupHours <= 0) return "未启用";
            DateTime last;
            if (!DateTime.TryParse(inst.LastBackupAt, out last)) return "待首次备份";
            var next = last.AddHours(inst.AutoBackupHours);
            var span = next - DateTime.Now;
            if (span.TotalSeconds <= 0) return "即将执行";
            if (span.TotalHours >= 1) return string.Format("{0} 小时 {1} 分后", (int)span.TotalHours, span.Minutes);
            return string.Format("{0} 分钟后", Math.Max(1, (int)span.TotalMinutes));
        }

        /// <summary>手动立即为某实例备份一次（不受 AutoBackupHours 限制）。</summary>
        public static void BackupNow(InstanceConfig inst)
        {
            if (inst == null) return;
            var t = new Thread(() => { try { RunBackup(inst); } catch { } }) { IsBackground = true };
            t.Start();
        }
    }
}
