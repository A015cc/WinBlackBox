using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WinBlackBox
{
    static class Report
    {
        static string Date(long t)
        {
            return Env.Local(t).ToString("yyyy-MM-dd HH:mm:ss");
        }

        static string Csv(string s)
        {
            s = s ?? "";
            string normalized = s.TrimStart();
            if (normalized.Length > 0 && "=@+-".Contains(normalized[0]) && double.IsNaN(Env.D(s)))
                s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        static string Stat(List<Sample> samples, int i, string name, string unit)
        {
            var v = samples.Where(x => !double.IsNaN(x.V[i]) && x.V[i] >= 0).OrderBy(x => x.V[i]).ToList();
            if (v.Count == 0)
                return name + Env.L("   no valid samples", "   无有效读数");
            var peak = v.Last();
            return name + Env.L("   mean ", "   均值 ") + Env.F(v.Average(x => x.V[i]), unit, "0.##") +
                "   P95 " + v[(int)Math.Ceiling(v.Count * 0.95) - 1].F(i, unit, "0.##") +
                Env.L("   peak ", "   峰值 ") + peak.F(i, unit, "0.##") + "  (" + Date(peak.T) + ")";
        }

        public static string Export(Store db, long a, long b, long focus, Incident selected)
        {
            var list = Sample.Load(db, a, b);
            var ev = Incident.Load(db, a, b);
            string path = Path.Combine(Env.Reports, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(path);
            var text = new StringBuilder();
            text.AppendLine("WinBlackBox   /   " + Environment.MachineName + Env.L("   /   local time", "   /   本机时间"));
            text.AppendLine(Env.L("Range  ", "区间  ") + Date(a) + Env.L(" to ", " 至 ") + Date(b) + Env.L("    Exported  ", "    生成时间  ") + Date(Env.Now));
            text.AppendLine(Env.L("Focus  ", "选中  ") + Date(focus) + (selected != null ? "   " + selected.Title : ""));
            text.AppendLine(Env.L("Samples ", "采样 ") + list.Count + Env.L("    Events ", " 条    事件 ") + ev.Count + Env.L("", " 条"));
            text.AppendLine();
            if (list.Count > 0)
            {
                text.AppendLine(Env.L("Recorded interval  ", "实际采样范围  ") + Date(list.First().T) + Env.L(" to ", " 至 ") + Date(list.Last().T));
                int gaps = 0;
                for (int i = 1; i < list.Count; i++)
                    if (list[i].T - list[i - 1].T > Env.GapMs)
                    {
                        if (gaps++ < 10)
                            text.AppendLine(Env.L("Gap   ", "记录间隔过长   ") + Date(list[i - 1].T) + Env.L(" to ", " 至 ") + Date(list[i].T));
                    }

                if (gaps > 10)
                    text.AppendLine(Env.L("Gaps ", "总间隔异常 ") + gaps + Env.L(" (first 10 shown)", " 次，以上列出前 10 次。"));
                text.AppendLine(Env.L("\r\nSample statistics    P95 is the 95th percentile of valid samples", "\r\n采样统计    P95 为第 95 百分位，仅统计有效读数"));
                foreach (var x in new[]
                {
                    new { I = Metric.Cpu, N = "CPU", U = "%" },
                    new { I = Metric.Ram, N = Env.L("Physical memory", "物理内存"), U = "%" },
                    new { I = Metric.Commit, N = Env.L("Memory commit", "内存提交"), U = "%" },
                    new { I = Metric.Gpu, N = "GPU", U = "%" },
                    new { I = Metric.GpuTemp, N = Env.L("GPU temperature", "GPU 温度"), U = " °C" },
                    new { I = Metric.GpuPower, N = Env.L("GPU power", "GPU 功耗"), U = " W" },
                    new { I = Metric.CpuTemp, N = Env.L("CPU temperature", "CPU 温度"), U = " °C" },
                    new { I = Metric.CpuPower, N = Env.L("CPU package power", "CPU 封装功耗"), U = " W" },
                    new { I = Metric.Latency, N = Env.L("Slowest mean disk latency", "各盘中最高平均响应"), U = " ms" },
                    new { I = Metric.Ping, N = Env.L("Gateway RTT", "网关往返"), U = " ms" },
                    new { I = Metric.Connections, N = Env.L("TCPv4 established", "IPv4 TCP 已建立连接"), U = "" },
                    new { I = Metric.Retransmits, N = Env.L("TCPv4 retransmissions", "IPv4 TCP 重传"), U = Env.L(" segments/s", " 段/秒") },
                    new { I = Metric.Dpc, N = "DPC", U = "%" }
                })
                    text.AppendLine(Stat(list, x.I, x.N, x.U));
                text.AppendLine(Env.L("No gateway response ", "网关未响应 ") + list.Count(x => x.V[Metric.Ping] == -1) + Env.L(" times, no gateway ", " 次，无可用网关 ") + list.Count(x => x.V[Metric.Ping] == -2) + Env.L(" times.", " 次。"));
                var p = Sample.Nearest(list, focus);
                if (Math.Abs(p.T - focus) <= Env.GapMs)
                {
                    text.AppendLine(Env.L("\r\nNearest sample   ", "\r\n选中时间附近   ") + Date(p.T));
                    text.AppendLine("CPU " + p.F(Metric.Cpu, "%") + "   GPU " + p.F(Metric.Gpu, "%") + Env.L("   Memory ", "   内存 ") + p.F(Metric.Ram, "%") + Env.L("   Gateway ", "   网关 ") + p.Ping);
                    text.AppendLine(Env.L("CPU by process (share of machine)\n", "CPU 进程（整机占比）\n") + p.Row[Metric.TopCpu] +
                        Env.L("\nWorking sets\n", "\n内存进程（工作集）\n") + p.Row[Metric.TopMemory] + Env.L("\nDisks\n", "\n磁盘\n") + p.Row[Metric.Disks]);
                }
                else
                    text.AppendLine(Env.L("No sample within 15 seconds of the selected time.", "所选时刻 15 秒内没有采样。"));
            }
            else
                text.AppendLine(Env.L("No samples in this range. System load is unknown.", "该时段无性能采样，无法据此推断当时负载。"));
            text.AppendLine(Env.L("\r\nEvents    ", "\r\n事件记录    共 ") + ev.Count + Env.L(" in chronological order", " 条，按时间从早到晚排列"));
            foreach (var e in ev.AsEnumerable().Reverse())
            {
                text.AppendLine(Date(e.T) + "   [" + e.Label + "] " + e.Title + "   " + e.Src);
                if (!string.IsNullOrEmpty(e.Detail))
                    text.AppendLine("  " + e.Detail);
            }

            text.AppendLine(Env.L("\r\nSampling can miss brief spikes. Gateway ICMP only measures local reachability. Coincidence does not establish cause.", "\r\n注意    采样可能漏掉短时尖峰。网关探测只反映局域网 ICMP 响应。事件同时发生不代表因果。"));
            text.AppendLine(Env.L("Blank CSV fields are unavailable. Gateway -1 means no response, -2 means no gateway. Rates are in MiB/s.", "CSV 中空值表示不可用。网关 -1 表示无响应，-2 表示无网关。网络流量单位为 MiB/s。"));
            text.AppendLine(Env.L("Check device names, event details and process names before sharing.", "报告包含设备名和部分进程名，分享前请检查。"));
            File.WriteAllText(Path.Combine(path, "summary.txt"), text.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true));
            using (var output = new StreamWriter(Path.Combine(path, "samples.csv"), false, new UTF8Encoding(true)))
            {
                output.WriteLine("LocalTime,CPU_pct,Memory_pct,Free_GiB,Commit_pct,GPU_pct,GPU_C,GPU_W,VRAM_MiB,CPU_C,CPU_W," +
                    "Read_MiBps,Write_MiBps,MaxMeanDisk_ms,BusiestDisk_pct,Receive_MiBps,Send_MiBps,Gateway_ms,TCPv4Established," +
                    "TCPv4RetransmitsPerSec,TopCPU,TopMemory,Disks,NIC,SystemFree_GiB,DataFree_GiB,Interval_s,DPC_pct");
                foreach (var x in list)
                    output.WriteLine(Csv(Env.Local(x.T).ToString("yyyy-MM-dd HH:mm:ss.fff")) + "," + string.Join(",", x.Row.Skip(1).Select(Csv)));
            }

            return path;
        }
    }
}
