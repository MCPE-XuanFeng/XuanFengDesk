using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace XuanFengDesk
{
    public class ImportInfo
    {
        public string Module;
        public bool Resolved;
        public string Hint;
    }

    public class PeDiagnostic
    {
        public bool IsValidPe;
        public string Machine = "";
        public bool Is64Bit;
        public List<ImportInfo> Imports = new List<ImportInfo>();
        public List<ImportInfo> Missing = new List<ImportInfo>();
        public string Error = "";

        /// <summary>运行期探测得到的真实结论（区别于静态导入表推断）。</summary>
        public string LaunchVerdict = "";

        public bool HasUcrtGap
        {
            get
            {
                foreach (var m in Missing)
                    if (m.Module.ToLowerInvariant().StartsWith("api-ms-win-crt")) return true;
                return false;
            }
        }

        public string Summary
        {
            get
            {
                if (!IsValidPe) return "不是有效 PE 文件：" + Error;
                if (Missing.Count == 0) return Machine + " · 依赖齐全";
                var sb = new StringBuilder();
                foreach (var m in Missing) sb.Append(m.Module).Append(' ');
                return Machine + " · 缺少 " + Missing.Count + " 个依赖：" + sb.ToString().Trim();
            }
        }
    }

    /// <summary>
    /// PE 导入表解析 + 依赖探测。
    /// 用途：0.14.x 开服包自带 PHP 7.0 需要 VC14(2015) 运行库；
    /// 在无运行库的机器上 php.exe 会以 0xC0000135 (STATUS_DLL_NOT_FOUND) 静默退出，
    /// 原版 CMD 脚本只会闪退。这里提前把缺失的 DLL 名读出来，给出一键修复指引。
    /// </summary>
    public static class PeInspector
    {
        // Windows 系统目录里必然存在的“系统 DLL”白名单：这些不检查。
        // 注意 api-ms-win-crt-* 属于 UCRT apiset，Windows 10 之前或精简系统（如测试用的 Server 2019 裁剪镜像）
        // 常常缺失，必须实际探测，不能靠前缀放行——这正是 0.14 开服包 php.exe 静默 0xC0000135 退出的原因。
        static readonly string[] SysPrefixes = {
            "ext-ms-win-", "api-ms-win-core-", "api-ms-win-security-", "api-ms-win-service-",
            "api-ms-win-shell-", "api-ms-win-shcore-", "kernel32", "user32", "gdi32", "advapi32", "shell32",
            "ole32", "oleaut32", "comctl32", "comdlg32", "ws2_32", "wsock32", "winmm", "version",
            "shlwapi", "uxtheme", "dwmapi", "crypt32", "bcrypt", "ncrypt", "secur32", "imm32",
            "rpcrt4", "setupapi", "iphlpapi", "dnsapi", "mswsock", "ntdll", "msvcrt", "userenv",
            "psapi", "dbghelp", "wldap32", "netapi32", "wtsapi32", "powrprof", "propsys", "urlmon",
            "wininet", "odbc32", "pdh", "msimg32", "usp10", "gdiplus", "mpr", "mscoree", "winspool",
            "normaliz", "sspicli", "combase", "clbcatq", "msacm32", "avrt", "sechost",
            "hid", "cfgmgr32", "bcryptprimitives", "profapi", "wintrust", "cryptbase", "dhcpcsvc",
            "winhttp", "dwrite", "d2d1", "d3d11", "d3d9", "dxgi", "opengl32", "glu32",
            "ucrtbase", "msvcp_win", "vcruntime140_1", "winrt", "dcomp", "uxtheme"
        };

        /// <summary>api-ms-win-crt-* 这些 UCRT apiset 必须真实存在（Win10 起才随系统提供）。</summary>
        static bool IsCrtApiSet(string lower) { return lower.StartsWith("api-ms-win-crt-"); }

        public static PeDiagnostic Inspect(string exePath)
        {
            var r = new PeDiagnostic();
            try
            {
                if (!File.Exists(exePath)) { r.Error = "文件不存在"; return r; }
                var dir = Path.GetDirectoryName(exePath);
                using (var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var br = new BinaryReader(fs))
                {
                    if (fs.Length < 0x100) { r.Error = "文件太小"; return r; }
                    if (br.ReadUInt16() != 0x5A4D) { r.Error = "缺少 MZ 头"; return r; }
                    fs.Position = 0x3C;
                    int peOff = br.ReadInt32();
                    if (peOff <= 0 || peOff + 24 > fs.Length) { r.Error = "PE 偏移非法"; return r; }
                    fs.Position = peOff;
                    if (br.ReadUInt32() != 0x00004550) { r.Error = "缺少 PE 签名"; return r; }
                    ushort machine = br.ReadUInt16();
                    r.Is64Bit = machine == 0x8664;
                    r.Machine = machine == 0x8664 ? "x64" : machine == 0x014c ? "x86" : "0x" + machine.ToString("X4");
                    r.IsValidPe = true;
                    br.ReadUInt16(); // sections
                    br.ReadUInt32(); // timestamp
                    br.ReadUInt32(); // symtab
                    br.ReadUInt32(); // nsyms
                    int optSize = br.ReadUInt16();
                    br.ReadUInt16(); // characteristics
                    long optOff = fs.Position;

                    // OptionalHeader: magic 0x10B=PE32, 0x20B=PE32+
                    fs.Position = optOff;
                    ushort magic = br.ReadUInt16();
                    bool pe32plus = magic == 0x20B;
                    // DataDirectory offset: PE32 +96, PE32+ +112；索引 1 = Import Table
                    long ddOff = optOff + (pe32plus ? 112 : 96);
                    fs.Position = ddOff + 8; // 第 1 项 (Import)
                    int importRva = br.ReadInt32();
                    int importSize = br.ReadInt32();
                    if (importRva <= 0) return r;

                    // 段表
                    long secOff = optOff + optSize;
                    var sections = new List<Tuple<string, int, int, int, int>>();
                    for (int i = 0; i < 32; i++)
                    {
                        long pos = secOff + i * 40;
                        if (pos + 40 > fs.Length) break;
                        fs.Position = pos;
                        var nameB = br.ReadBytes(8);
                        string nm = Encoding.ASCII.GetString(nameB).TrimEnd('\0');
                        if (nm.Length == 0) break;
                        int vsize = br.ReadInt32();
                        int vaddr = br.ReadInt32();
                        int rawsize = br.ReadInt32();
                        int rawptr = br.ReadInt32();
                        br.ReadBytes(16);
                        sections.Add(Tuple.Create(nm, vaddr, Math.Max(vsize, rawsize), rawptr, rawsize));
                    }

                    Func<int, long> rva2off = rva =>
                    {
                        foreach (var s in sections)
                            if (rva >= s.Item2 && rva < s.Item2 + s.Item3) return s.Item4 + (rva - s.Item2);
                        return -1;
                    };

                    long impOff = rva2off(importRva);
                    if (impOff < 0) return r;

                    // 遍历 IMAGE_IMPORT_DESCRIPTOR (20 字节)
                    for (int i = 0; i < 512; i++)
                    {
                        long d = impOff + i * 20;
                        if (d + 20 > fs.Length) break;
                        fs.Position = d;
                        int oft = br.ReadInt32();
                        br.ReadInt32(); br.ReadInt32(); // timestamp, forwarder
                        int nameRva = br.ReadInt32();
                        int ft = br.ReadInt32();
                        if (oft == 0 && nameRva == 0 && ft == 0) break;
                        if (nameRva == 0) continue;
                        long nameOff = rva2off(nameRva);
                        if (nameOff < 0) continue;
                        fs.Position = nameOff;
                        var buf = new List<byte>();
                        while (fs.Position < fs.Length && buf.Count < 260)
                        {
                            byte b = br.ReadByte();
                            if (b == 0) break;
                            buf.Add(b);
                        }
                        string mod = Encoding.ASCII.GetString(buf.ToArray());
                        if (mod.Length == 0) continue;
                        r.Imports.Add(new ImportInfo { Module = mod, Resolved = true });
                    }
                }

                // 依赖解析：本地目录 → System32 → SysWOW64 → 白名单系统 DLL
                var sys32 = Environment.SystemDirectory;
                var syswow = Path.Combine(Path.GetDirectoryName(sys32) ?? "C:\\Windows", "SysWOW64");
                foreach (var imp in r.Imports)
                {
                    string lower = imp.Module.ToLowerInvariant();
                    bool crtApiSet = IsCrtApiSet(lower);
                    if (!crtApiSet && IsSystemDll(lower)) continue;
                    bool found = File.Exists(Path.Combine(dir, imp.Module))
                                 || File.Exists(Path.Combine(sys32, imp.Module))
                                 || File.Exists(Path.Combine(syswow, imp.Module));
                    imp.Resolved = found;
                    if (!found)
                    {
                        imp.Hint = crtApiSet ? UcrtHint : GuessProvider(lower);
                        r.Missing.Add(imp);
                    }
                }
                // 额外：x64 系统上跑 x86 PHP 需要 SysWOW64 里的 vcruntime；这里补一条总账
                if (r.Missing.Count > 0)
                {
                    bool anyCrt = false;
                    foreach (var m in r.Missing) if (m.Module.ToLowerInvariant().StartsWith("api-ms-win-crt")) anyCrt = true;
                    if (anyCrt) r.Error = "本机缺少通用 C 运行时（UCRT）";
                }
            }
            catch (Exception ex) { r.Error = ex.Message; }
            return r;
        }

        static bool IsSystemDll(string lower)
        {
            foreach (var p in SysPrefixes)
                if (lower.StartsWith(p)) return true;
            return false;
        }

        const string UcrtHint = "通用 C 运行时 apiset —— 安装 vc_redist（2015-2022）对应位数即可补齐，或把 Windows 10+ 的 ucrt 目录一并分发";

        /// <summary>
        /// 运行期探测：直接拉起解释器执行一个无害参数，拿到真实退出码。
        /// 静态导入表只能证明“文件里声明要加载什么”，
        /// 真正是否加载成功要看加载器退出码：
        ///   0xC0000135 = STATUS_DLL_NOT_FOUND（缺 DLL）
        ///   0xC000007B = STATUS_INVALID_IMAGE_FORMAT（位数不匹配，常见于 x86 exe 旁边放了 x64 dll）
        /// </summary>
        public static string ProbeLaunch(string exe, string workDir, string arg = "-v")
        {
            try
            {
                var psi = new ProcessStartInfo(exe, arg)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = string.IsNullOrEmpty(workDir) ? Path.GetDirectoryName(exe) : workDir
                };
                using (var p = Process.Start(psi))
                {
                    var so = p.StandardOutput.ReadToEndAsync();
                    var se = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(6000))
                    {
                        try { p.Kill(); } catch { }
                        return "正常启动（6 秒内未退出）";
                    }
                    int code = p.ExitCode;
                    string text = "";
                    try { text = (so.Result ?? "") + (se.Result ?? ""); } catch { }
                    text = text.Trim();
                    switch (unchecked((uint)code))
                    {
                        case 0xC0000135:
                            return "0xC0000135 STATUS_DLL_NOT_FOUND：缺少 DLL —— 按导入表结论为 UCRT/VC++ 运行库缺失";
                        case 0xC000007B:
                            // 注意：UCRT apiset 缺失时 Windows 10 加载器也会谎报 007B，
                            // 所以要用静态导入表交叉验证，不能只凭退出码下结论。
                            return "0xC000007B STATUS_INVALID_IMAGE_FORMAT：可能原因有两条 —— "
                                 + "(a) 本机缺少 x86 UCRT apiset（加载器把缺失误报为格式错误，PHP7 最常见的成因）；"
                                 + "(b) 程序目录里混入了位数不符的 DLL";
                        case 0xC0000142:
                            return "0xC0000142 STATUS_DLL_INIT_FAILED：DLL 初始化失败（常见于扩展与 PHP 版本不匹配）";
                        case 0: return "退出码 0，输出：" + (text.Length > 0 ? text.Split('\n')[0] : "（无输出）");
                        default: return "退出码 0x" + unchecked((uint)code).ToString("X8") + (text.Length > 0 ? "：" + text.Split('\n')[0] : "");
                    }
                }
            }
            catch (Exception ex) { return "探测失败：" + ex.Message; }
        }

        static string GuessProvider(string lower)
        {
            if (lower.StartsWith("vcruntime") || lower.StartsWith("msvcp") || lower.StartsWith("concrt")
                || lower.StartsWith("vccorlib") || lower.StartsWith("msvcr") || lower.StartsWith("ucrtbase"))
                return "Microsoft Visual C++ 运行库（x86 装 vc_redist.x86.exe，x64 装 vc_redist.x64.exe）";
            if (lower.StartsWith("cygwin")) return "Cygwin1.dll —— 应随服务端工具目录一起提供，检查是否被拦截";
            if (lower.StartsWith("php")) return "PHP 扩展 DLL —— 应从 bin\\php\\ext 加载，检查 extension_dir";
            if (lower.StartsWith("pthreadvc")) return "pthreads 运行库 —— 需与 PHP 同版本（PHP7 用 pthreadVC2.dll）";
            if (lower.StartsWith("libeay") || lower.StartsWith("ssleay") || lower.StartsWith("libssl") || lower.StartsWith("libcrypto"))
                return "OpenSSL 库 —— 需与 PHP 版本匹配并放在同一目录";
            return "请安装对应的运行库或将该 DLL 放入程序目录";
        }
    }
}
