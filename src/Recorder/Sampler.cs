using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace WinBlackBox
{
    sealed class Sampler : IDisposable
    {
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [StructLayout(LayoutKind.Sequential)]
        struct Memory
        {
            public uint len, load;
            public ulong total, avail, page, availpage, virt, availvirt, availEx;
        }

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref Memory m);
        readonly PerformanceCounters perf = new PerformanceCounters();
        readonly NvidiaGpu gpu = new NvidiaGpu();
        long last, prevIdle, prevTotal, rx, tx, netAt;
        string nicId;
        Dictionary<int, long> times = new Dictionary<int, long>();
        readonly Alerts alerts = new Alerts();
        long errors;
        void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                if (Env.Now >= errors)
                {
                    Env.Log("Sampler " + e.Message);
                    errors = Env.Now + 60000;
                }
            }
        }

        void ReadCpu(double[] v)
        {
            long idle, k, u;
            if (GetSystemTimes(out idle, out k, out u))
            {
                long total = k + u;
                if (prevTotal > 0 && total > prevTotal)
                    v[Metric.Cpu] = Math.Min(100, Math.Max(0, 100.0 * (1 - (double)(idle - prevIdle) / (total - prevTotal))));
                prevIdle = idle;
                prevTotal = total;
            }

            Memory m = new Memory();
            m.len = (uint)Marshal.SizeOf(m);
            if (GlobalMemoryStatusEx(ref m) && m.total > 0)
            {
                v[Metric.Ram] = 100.0 * (1 - (double)m.avail / m.total);
                v[Metric.Available] = m.avail / 1073741824.0;
            }
        }

        void Processes(double dt, out string cpu, out string mem)
        {
            var next = new Dictionary<int, long>();
            var c = new List<KeyValuePair<string, double>>();
            var r = new List<KeyValuePair<string, double>>();
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                    try
                    {
                        if (p.Id == 0)
                            continue;
                        string name = p.ProcessName.Replace("\n", " ").Replace("\r", " ");
                        r.Add(new KeyValuePair<string, double>(name, p.WorkingSet64 / 1048576.0));
                        long current = p.TotalProcessorTime.Ticks, previous;
                        if (dt > 0 && times.TryGetValue(p.Id, out previous) && current > previous)
                        {
                            double x = (current - previous) / (100000.0 * Environment.ProcessorCount * dt);
                            if (x >= 0.05 && x <= 100)
                                c.Add(new KeyValuePair<string, double>(name, x));
                        }

                        next[p.Id] = current;
                    }
                    catch (System.ComponentModel.Win32Exception)
                    { /* Protected process. */
                    }
                    catch (InvalidOperationException)
                    { /* Process exited. */
                    }
            }

            times = next;
            cpu = string.Join("\n", c.OrderByDescending(z => z.Value).Take(3).Select(z => z.Key + "   " + Env.F(z.Value, "%", "0.0")));
            mem = string.Join("\n", r.OrderByDescending(z => z.Value).Take(3).Select(z => z.Key + "   " + Env.F(z.Value, " MiB", "0")));
        }

        string Network(long t, double[] v)
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().OrderBy(x => x.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 0 : 1))
            {
                if (n.OperationalStatus != OperationalStatus.Up || (n.NetworkInterfaceType != NetworkInterfaceType.Ethernet && n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211))
                    continue;
                var gw = n.GetIPProperties().GatewayAddresses.Select(g => g.Address).FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork && !ip.Equals(IPAddress.Any));
                if (gw == null)
                    continue;
                var stat = n.GetIPStatistics();
                double dt = (t - netAt) / 1000.0;
                if (nicId == n.Id && dt > 0 && dt < 15 && stat.BytesReceived >= rx && stat.BytesSent >= tx)
                {
                    v[Metric.Receive] = (stat.BytesReceived - rx) / dt / 1048576;
                    v[Metric.Send] = (stat.BytesSent - tx) / dt / 1048576;
                }

                rx = stat.BytesReceived;
                tx = stat.BytesSent;
                netAt = t;
                nicId = n.Id;
                try
                {
                    using (var p = new Ping())
                    {
                        var reply = p.Send(gw, 550);
                        v[Metric.Ping] = reply.Status == IPStatus.Success ? reply.RoundtripTime : -1;
                    }
                }
                catch (PingException)
                {
                    v[Metric.Ping] = -1;
                }

                return n.Name;
            }

            nicId = null;
            v[Metric.Ping] = -2;
            return Env.L("No IPv4 gateway", "无 IPv4 网关");
        }

        static double Space(string drive)
        {
            return new DriveInfo(drive).AvailableFreeSpace / 1073741824.0;
        }

        public void Tick(Store db)
        {
            long t = Env.Now;
            double dt = last == 0 ? 0 : (t - last) / 1000.0;
            var v = Enumerable.Repeat(double.NaN, Metric.Count).ToArray();
            string cpu = "", mem = "", disks = "", nic = "";
            Try(() => ReadCpu(v));
            Try(() =>
            {
                if (perf.Collect())
                {
                    v[Metric.Commit] = perf.Get("commit");
                    v[Metric.Connections] = perf.Get("tcp");
                    v[Metric.Retransmits] = perf.Get("rt");
                    v[Metric.Dpc] = perf.Get("dpc");
                    disks = perf.Disk(v);
                }
            });
            Try(() => gpu.Read(v));
            Try(() => CpuPackage.Read(v));
            Try(() => Processes(dt, out cpu, out mem));
            Try(() => v[Metric.SystemFree] = Space(Path.GetPathRoot(Environment.SystemDirectory)));
            Try(() => v[Metric.DataFree] = Space(Path.GetPathRoot(Env.Data)));
            Try(() => nic = Network(t, v));
            if (last > 0)
                v[Metric.Interval] = dt;
            bool gap = last != 0 && (t - last > Env.GapMs || dt <= 0);
            if (gap)
            {
                foreach (int i in new[]
                {
                    Metric.Cpu,
                    Metric.Read,
                    Metric.Write,
                    Metric.Latency,
                    Metric.Busy,
                    Metric.Receive,
                    Metric.Send,
                    Metric.Retransmits,
                    Metric.Dpc
                })
                    v[i] = double.NaN;
                cpu = "";
                disks = "";
                alerts.Reset();
            }

            Sample.Save(db, t, v, cpu, mem, disks, nic);
            if (gap)
                db.Event(t, "Recorder", Env.L("Sampling gap · ", "采样间隔异常 · ") + Env.F(dt, " s"), Env.L("Previous sample ", "上次采样 ") + Env.Local(last).ToString("yyyy-MM-dd HH:mm:ss") + Env.L(". Check sleep, system load or clock changes.", "。可能是睡眠、系统繁忙、时钟变化或采集器中断。"));
            last = t;
            alerts.Evaluate(db, t, v, cpu, mem, disks);
        }

        public void Dispose()
        {
            gpu.Dispose();
            perf.Dispose();
        }
    }
}
