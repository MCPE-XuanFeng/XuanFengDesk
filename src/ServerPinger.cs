using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace XuanFengDesk
{
    public class ServerStatus
    {
        public bool Online;
        public string Motd = "";
        public int Players;
        public int MaxPlayers;
        public string Version = "";
        public string GameMode = "";
        public int LatencyMs = -1;
        public string Error = "";
        public DateTime FetchedAt;

        public string PlayersText { get { return Online ? (Players + "/" + MaxPlayers) : "—"; } }
        public string PingText { get { return LatencyMs >= 0 ? (LatencyMs + " ms") : "—"; } }
    }

    /// <summary>
    /// 通过 MCPE RakNet 的 Unconnected Ping 获取服务端状态（在线人数 / MOTD / 版本）。
    ///
    /// 协议（Minecraft Bedrock Unconnected Ping，ID 0x01）：
    ///   请求: 0x01 | time(8, BE) | MAGIC(16) | clientGuid(8, BE)
    ///   响应: 0x1C | time(8) | serverGuid(8) | MAGIC(16) | len(2, BE) | utf8string
    /// 其中的 utf8string 是分号分隔的字段：
    ///   MCPE;MOTD;protocol;version;players;maxplayers;guid;levelName;gamemode;...
    ///
    /// 这套实现让桌面端能直接显示"谁在线"，而不只是"进程活着"。
    /// 纯 UDP、无依赖，不引入任何库。
    /// </summary>
    public static class ServerPinger
    {
        static readonly byte[] Magic =
        {
            0x00, 0xff, 0xff, 0x00, 0xfe, 0xfe, 0xfe, 0xfe,
            0xfd, 0xfd, 0xfd, 0xfd, 0x12, 0x34, 0x56, 0x78
        };

        public static ServerStatus Ping(string host, int port, int timeoutMs = 1200)
        {
            var st = new ServerStatus { FetchedAt = DateTime.Now };
            try
            {
                using (var udp = new UdpClient())
                {
                    udp.Client.ReceiveTimeout = timeoutMs;
                    udp.Client.SendTimeout = timeoutMs;
                    var ep = new IPEndPoint(ResolveHost(host), port);

                    var req = BuildRequest();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    udp.Send(req, req.Length, ep);

                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    var sw2 = System.Diagnostics.Stopwatch.StartNew();
                    byte[] resp = null;

                    // 轮询等待，因为 UdpClient.Receive 的 ReceiveTimeout 在某些情况下不精确
                    var deadline = DateTime.Now.AddMilliseconds(timeoutMs);
                    while (DateTime.Now < deadline)
                    {
                        if (udp.Available > 0)
                        {
                            resp = udp.Receive(ref remote);
                            break;
                        }
                        Thread.Sleep(15);
                    }
                    sw.Stop();

                    if (resp == null || resp.Length < 35)
                    {
                        st.Error = "无响应（服务端未运行或端口未开放）";
                        return st;
                    }

                    st.LatencyMs = (int)sw.ElapsedMilliseconds;
                    st.Online = true;
                    ParseResponse(resp, st);
                    return st;
                }
            }
            catch (SocketException se)
            {
                st.Error = "网络错误：" + se.SocketErrorCode;
                return st;
            }
            catch (Exception ex)
            {
                st.Error = ex.Message;
                return st;
            }
        }

        static IPAddress ResolveHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return IPAddress.Loopback;
            IPAddress ip;
            if (IPAddress.TryParse(host, out ip)) return ip;
            if (host == "localhost") return IPAddress.Loopback;
            var addrs = Dns.GetHostAddresses(host);
            foreach (var a in addrs) if (a.AddressFamily == AddressFamily.InterNetwork) return a;
            return addrs.Length > 0 ? addrs[0] : IPAddress.Loopback;
        }

        static byte[] BuildRequest()
        {
            var b = new byte[1 + 8 + 16 + 8];
            b[0] = 0x01;                                        // Unconnected Ping
            var ts = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
            WriteBE64(b, 1, ts);
            Array.Copy(Magic, 0, b, 9, 16);
            WriteBE64(b, 25, 0x0BADC0DE);                        // client guid
            return b;
        }

        static void WriteBE64(byte[] b, int off, long v)
        {
            for (int i = 0; i < 8; i++) b[off + i] = (byte)((v >> (56 - i * 8)) & 0xFF);
        }

        static long ReadBE64(byte[] b, int off)
        {
            long v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | b[off + i];
            return v;
        }

        static void ParseResponse(byte[] resp, ServerStatus st)
        {
            // 跳过 0x1C + time(8) + serverGuid(8) + magic(16) = 33
            int off = 33;

            // 不同实现字段顺序略有差异：有的是 [len][str]，有的直接 [str]
            int len = (resp[off] << 8) | resp[off + 1];
            int strOff = off + 2;
            if (len <= 0 || strOff + len > resp.Length)
            {
                // 回退：按剩余字节直接解码，交给分号分割
                strOff = off;
                len = resp.Length - off;
            }

            var text = Encoding.UTF8.GetString(resp, strOff, Math.Min(len, resp.Length - strOff)).Trim('\0', ' ');
            if (text.Length == 0) { st.Error = "响应为空"; return; }

            var parts = text.Split(';');
            // MCPE;MOTD;protocol;version;players;maxplayers;guid;levelName;gamemode;...
            if (parts.Length >= 2) st.Motd = parts[1];
            if (parts.Length >= 4) st.Version = parts[3];
            if (parts.Length >= 5) { int n; if (int.TryParse(parts[4], out n)) st.Players = n; }
            if (parts.Length >= 6) { int n; if (int.TryParse(parts[5], out n)) st.MaxPlayers = n; }
            if (parts.Length >= 9) st.GameMode = parts[8];

            if (st.Motd.Length == 0) st.Motd = text.Length > 60 ? text.Substring(0, 60) : text;
        }

        /// <summary>
        /// 一次探测给出"可连性"结论，供仪表盘直接展示。
        /// host 为公网地址时建议传入；本机测试用 127.0.0.1。
        /// </summary>
        public static ServerStatus PingLocal(int port, int timeoutMs = 1200)
        {
            return Ping("127.0.0.1", port, timeoutMs);
        }
    }
}
