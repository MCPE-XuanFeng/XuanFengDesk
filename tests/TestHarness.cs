using System;
using System.IO;
using System.Text;
using XuanFengDesk;

class TestHarness
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        int fail = 0;
        if (args.Length == 0) { Console.WriteLine("用法: XuanFengTest <服务端目录> [exe...]"); return 2; }

        var dir = args[0];
        Console.WriteLine("=== 1. ServerScanner ===");
        var L = ServerScanner.Scan(dir);
        Console.WriteLine("  类型        : " + L.Kind);
        Console.WriteLine("  入口        : " + L.Entry + "  (found=" + L.EntryFound + ")");
        Console.WriteLine("  入口全路径  : " + L.EntryFull + "  exists=" + File.Exists(L.EntryFull));
        Console.WriteLine("  PHP         : " + (L.PhpExe ?? "<null>"));
        Console.WriteLine("  Java        : " + (L.JavaExe ?? "<null>"));
        Console.WriteLine("  MOTD        : " + L.Motd);
        Console.WriteLine("  端口        : " + L.Port);
        Console.WriteLine("  最大人数    : " + L.MaxPlayers);
        Console.WriteLine("  插件数      : " + L.Plugins.Count);
        Console.WriteLine("  世界数      : " + L.Worlds.Count);
        foreach (var w in L.Warnings) Console.WriteLine("  [warn] " + w);
        foreach (var n in L.Notes) Console.WriteLine("  [note] " + n);

        if (!L.EntryFound) { Console.WriteLine("FAIL: 未识别入口"); fail++; }
        if (L.PhpExe == null && L.Kind == "pocketmine") { Console.WriteLine("FAIL: 未识别 PHP"); fail++; }

        Console.WriteLine();
        Console.WriteLine("=== 2. PE 依赖诊断 ===");
        foreach (var target in new[] { L.PhpExe })
        {
            if (target == null) continue;
            var d = PeInspector.Inspect(target);
            Console.WriteLine("  " + Path.GetFileName(target) + " : " + d.Summary);
            Console.WriteLine("  导入表(" + d.Imports.Count + ") : ");
            foreach (var i in d.Imports)
                Console.WriteLine("     " + (i.Resolved ? "  " : "MISSING ") + i.Module);
            if (d.Missing.Count > 0)
            {
                Console.WriteLine("  缺失：" + d.Missing.Count);
                foreach (var m in d.Missing) Console.WriteLine("     - " + m.Module + " -> " + m.Hint);
            }
            if (!d.IsValidPe) { Console.WriteLine("FAIL: PE 解析失败 " + d.Error); fail++; }
            if (d.Imports.Count == 0) { Console.WriteLine("FAIL: 导入表为空"); fail++; }
        }

        Console.WriteLine();
        Console.WriteLine("=== 3. 启动参数构建 ===");
        var inst = new InstanceConfig { Kind = L.Kind, Dir = dir, Entry = L.Entry };
        App.Conf = new AppConfig { AnsiConsole = true };
        var rt = new ServerRuntime();
        var argv = rt.BuildArgs(inst, L);
        Console.WriteLine("  " + string.Join(" ", argv.ToArray()));
        if (argv.Count == 0) { Console.WriteLine("FAIL: 参数为空"); fail++; }
        if (argv[0] == null || !File.Exists(argv[0])) Console.WriteLine("  [warn] 解释器不存在（本机未装运行库时预期如此）");

        Console.WriteLine();
        Console.WriteLine("=== 4. 进程实测（10 秒） ===");
        var got = new StringBuilder();
        string err;
        bool started = rt.Start(inst, L, out err);
        Console.WriteLine("  Start=" + started + (err != null ? (" err=" + err) : ""));
        if (started)
        {
            rt.OutputLine += l => { got.AppendLine(l); Console.WriteLine("  [out] " + l); };
            System.Threading.Thread.Sleep(6000);
            Console.WriteLine("  Running=" + rt.Running);
            var s = rt.Sample();
            if (s != null) Console.WriteLine("  PID=" + s.Pid + " MEM=" + s.MemoryMb + "MB");
            rt.Send("stop");
            System.Threading.Thread.Sleep(2500);
            if (rt.Running) rt.KillTree();
        }
        else
        {
            Console.WriteLine("  [info] 进程未能启动（这与开服包缺少 VC 运行库的现象一致）");
        }

        Console.WriteLine();
        Console.WriteLine(fail == 0 ? "RESULT: PASS (fail=0)" : ("RESULT: FAIL (fail=" + fail + ")"));
        return fail;
    }
}
