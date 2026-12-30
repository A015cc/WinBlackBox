using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace WinBlackBox
{
    static class Events
    {
        static string Cut(string input)
        {
            string s = input ?? "";
            return s.Length > 220 ? s.Substring(0, 220) : s;
        }

        static string Value(IList<EventProperty> p, int index)
        {
            return index < p.Count ? Cut(Convert.ToString(p[index].Value)) : "";
        }

        static string Code(IList<EventProperty> p)
        {
            uint n;
            return uint.TryParse(Value(p, 0), out n) && n != 0 ? " · 0x" + n.ToString("X8") : "";
        }

        // EventLog 6008 contains local and UTC SYSTEMTIME structures. Only trust a
        // plausible prior UTC date. Keep the original log time in the description.
        internal static long ShutdownTime(byte[] data, long written, long now)
        {
            if (data == null || data.Length < 32)
                return written;
            try
            {
                Func<int, int> part = i => BitConverter.ToUInt16(data, i * 2 + 16);
                var utc = new DateTime(part(0), part(1), part(3), part(4), part(5), part(6), DateTimeKind.Utc);
                long reported = Env.Time(utc);
                if (reported < written && reported > now - Env.EventDays * Env.DayMs)
                    return reported;
            }
            catch (ArgumentOutOfRangeException)
            {
            }

            return written;
        }

        static Incident Read(EventRecord e)
        {
            if (!e.TimeCreated.HasValue)
                return null;
            long t = Env.Time(e.TimeCreated.Value);
            string provider = e.ProviderName ?? "", s = provider.ToLowerInvariant();
            string kind, title, detail = "", category = "";
            int id = e.Id;
            string key = e.LogName + "/" + e.RecordId + "/" + t;
            string source = e.MachineName + "  ·  " + provider + "  #" + id;
            if (s == "microsoft-windows-kernel-power" && id == 41)
            {
                category = "restart";
                kind = "System";
                title = Env.L("Unexpected restart", "异常重启") + Code(e.Properties);
                detail = Env.L("Logged during startup. This timestamp may be later than the failure.", "这是恢复启动后写入的记录，时间不代表故障发生时刻。");
            }
            else if (s == "eventlog" && id == 6008)
            {
                var props = e.Properties;
                kind = "System";
                title = Env.L("Unexpected shutdown", "上次意外关机");
                detail = Env.L("Windows estimate ", "Windows 报告的上次意外关机时间 ") + Regex.Replace(Value(props, 1) + " " + Value(props, 0), @"\p{Cf}", "") + Env.L(" · Logged ", "。日志写入于 ") + Env.Local(t).ToString("yyyy-MM-dd HH:mm:ss");
                var binary = props.Select(x => x.Value as byte[]).FirstOrDefault(x => x != null && x.Length >= 32);
                long estimate = ShutdownTime(binary, t, Env.Now);
                if (estimate != t)
                {
                    t = estimate;
                    category = "shutdown-estimate";
                    title += Env.L(" · estimate", " · 系统估时");
                }
            }
            else if (s == "microsoft-windows-wer-systemerrorreporting" && id == 1001)
            {
                var p = e.Properties;
                category = "bugcheck";
                kind = "System";
                title = Env.L("Bug check · ", "蓝屏报告 · ") + Value(p, 0).Split(' ')[0];
                detail = Env.L("Code and parameters  ", "停止代码与参数  ") + Value(p, 0) + Env.L("\nDump file  ", "\n转储文件  ") + Path.GetFileName(Value(p, 1)) + Env.L("\nLogged after restarting.", "\n时间为重启后报告写入时间。");
            }
            else if (s == "microsoft-windows-kernel-general" && (id == 12 || id == 13))
            {
                kind = "Power";
                category = id == 12 ? "boot" : "shutdown";
                title = id == 12 ? Env.L("Windows started", "Windows 启动") : Env.L("Windows shutting down", "Windows 正在关机");
            }
            else if (s == "microsoft-windows-kernel-power" && (id == 42 || id == 107))
            {
                kind = "Power";
                title = id == 42 ? Env.L("Entering sleep", "进入睡眠") : Env.L("Resumed from sleep", "从睡眠恢复");
            }
            else if (s == "microsoft-windows-whea-logger")
            {
                kind = "Hardware";
                title = e.Level == 3 ? Env.L("WHEA hardware warning", "WHEA 硬件警告") : Env.L("WHEA hardware event", "WHEA 硬件事件");
                detail = Env.L("See the Windows System log for hardware details.", "请在 Windows 系统日志中查看硬件详情。");
            }
            else if (s == "display" && id == 4101)
            {
                kind = "Hardware";
                title = Env.L("Display driver recovered", "显示驱动恢复响应");
                detail = Value(e.Properties, 0);
            }
            else if (s == "nvlddmkm")
            {
                kind = "Hardware";
                title = Env.L("NVIDIA driver event ", "NVIDIA 驱动事件 ") + id;
                detail = Value(e.Properties, 1);
            }
            else if (s == "disk" || s == "stornvme" || s == "storahci" || s == "ntfs" || s == "microsoft-windows-ntfs" || s == "volmgr" || s == "storport" || s == "iastorac")
            {
                kind = "Storage";
                title = provider + Env.L(" storage event ", " 存储事件 ") + id;
                detail = Env.L("Check this source and ID in the Windows System log.", "请在 Windows 系统日志中按来源和编号核对详情。");
            }
            else if (s == "iscsiprt" || s == "msiscsi")
            {
                kind = "Storage";
                title = id == 43 ? Env.L("iSCSI login timeout", "iSCSI 登录响应超时") : id == 1 ? Env.L("iSCSI connection failed", "iSCSI 目标连接失败") : Env.L("iSCSI event ", "iSCSI 事件 ") + id;
            }
            else if (s == "tcpip" && (id == 4227 || id == 4231))
            {
                kind = "Network";
                title = id == 4227 ? Env.L("Outgoing TCP connection failed", "TCP 传出连接失败") : Env.L("TCP ephemeral port unavailable", "TCP 临时端口分配失败");
                detail = Env.L("Compare with TCP connections and retransmissions.", "可对照同一时段的 TCP 连接数和重传率。");
            }
            else if (s == "microsoft-windows-dns-client" && id == 1014)
            {
                kind = "Network";
                title = Env.L("DNS timeout", "DNS 查询超时");
            }
            else if ((s == "e2fnexpress" || s == "e2fexpress") && id == 27)
            {
                kind = "Network";
                title = Env.L("Intel network adapter event 27", "Intel 网卡事件 27");
            }
            else if (s == "application error" && id == 1000)
            {
                var p = e.Properties;
                kind = "Apps";
                title = Value(p, 0) + Env.L(" crashed", " 崩溃");
                detail = Env.L("Module ", "故障模块 ") + Value(p, 3) + Env.L("   Exception ", "   异常代码 ") + Value(p, 6);
            }
            else if (s == "application hang" && id == 1002)
            {
                kind = "Apps";
                title = Value(e.Properties, 0) + Env.L(" stopped responding", " 无响应");
            }
            else
                return null;
            return new Incident(new[] { key, t.ToString(), kind, title, detail, source, category });
        }

        static void Flush(Store db, List<Incident> batch)
        {
            if (batch.Count == 0)
                return;
            db.Transaction(() =>
            {
                foreach (var e in batch)
                    db.Event(e.T, e.Kind, e.Title, e.Detail, e.Src, e.Key, e.Category);
            });
            batch.Clear();
        }

        public static bool Sync(Store db, long ms, WaitHandle stop)
        {
            bool ok = true;
            foreach (string log in new[]
            {
                "System",
                "Application"
            })
            {
                string condition = log == "System" ? "(Level=1 or Level=2 or Level=3 or EventID=12 or EventID=13 or EventID=42 or EventID=107 or EventID=1001)" : "(Provider[@Name='Application Error'] or Provider[@Name='Application Hang'])";
                string filter = "*[System[TimeCreated[timediff(@SystemTime) <= " + ms + "] and " + condition + "]]";
                try
                {
                    var q = new EventLogQuery(log, PathType.LogName, filter)
                    {
                        ReverseDirection = true
                    };
                    // Read Windows logs outside write transactions so sampling is never queued behind a full scan.
                    var batch = new List<Incident>();
                    using (var reader = new EventLogReader(q))
                    {
                        EventRecord record;
                        int scanned = 0;
                        while (scanned++ < 50000 && !stop.WaitOne(0) && (record = reader.ReadEvent()) != null)
                        {
                            using (record)
                            {
                                try
                                {
                                    var incident = Read(record);
                                    if (incident != null)
                                        batch.Add(incident);
                                }
                                catch (Exception ex)
                                {
                                    Env.Log("Event " + record.Id + " " + ex.Message);
                                }
                            }

                            if (batch.Count >= 128)
                                Flush(db, batch);
                        }
                    }

                    Flush(db, batch);
                }
                catch (Exception ex)
                {
                    Env.Log(log + " " + ex.Message);
                    ok = false;
                }
            }

            return ok;
        }
    }
}
