using System;
using System.Collections.Generic;
using System.Linq;

namespace WinBlackBox
{
    // These ordinals match schema version 1. Keep the CSV columns and SQL projection in sync.
    static class Metric
    {
        public const int Time = 0;
        public const int Cpu = 1;
        public const int Ram = 2;
        public const int Available = 3;
        public const int Commit = 4;
        public const int Gpu = 5;
        public const int GpuTemp = 6;
        public const int GpuPower = 7;
        public const int Vram = 8;
        public const int CpuTemp = 9;
        public const int CpuPower = 10;
        public const int Read = 11;
        public const int Write = 12;
        public const int Latency = 13;
        public const int Busy = 14;
        public const int Receive = 15;
        public const int Send = 16;
        public const int Ping = 17;
        public const int Connections = 18;
        public const int Retransmits = 19;
        public const int TopCpu = 20;
        public const int TopMemory = 21;
        public const int Disks = 22;
        public const int Nic = 23;
        public const int SystemFree = 24;
        public const int DataFree = 25;
        public const int Interval = 26;
        public const int Dpc = 27;
        public const int Count = 28;
    }

    sealed class Sample
    {
        public readonly long T;
        public readonly double[] V;
        public readonly string[] Row;

        public Sample(string[] row)
        {
            Row = row;
            T = long.Parse(row[Metric.Time]);
            V = new double[Metric.Count];
            for (int i = 1; i < V.Length; i++)
                V[i] = i >= Metric.TopCpu && i <= Metric.Nic ? double.NaN : Env.D(row[i]);
        }

        public static void Save(Store db, long t, double[] values, string cpu, string memory, string disks, string nic)
        {
            var row = values.Cast<object>().ToArray();
            row[Metric.Time] = t;
            row[Metric.TopCpu] = cpu;
            row[Metric.TopMemory] = memory;
            row[Metric.Disks] = disks;
            row[Metric.Nic] = nic;
            db.Rows("INSERT OR REPLACE INTO samples VALUES(" + string.Join(",", Enumerable.Repeat("?", Metric.Count)) + ")", row);
        }

        public string F(int i, string unit = "", string fmt = "0.#") { return Env.F(V[i], unit, fmt); }
        public string Ping
        {
            get
            {
                if (V[Metric.Ping] == -1) return Env.L("Timeout", "无响应");
                if (V[Metric.Ping] == -2) return Env.L("Offline", "无网关");
                return V[Metric.Ping] == 0 ? "<1 ms" : F(Metric.Ping, " ms");
            }
        }

        // Samples are loaded in timestamp order. Prefer the earlier sample on ties.
        public static Sample Nearest(IList<Sample> samples, long t)
        {
            if (samples.Count == 0) return null;
            int low = 0, high = samples.Count;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (samples[mid].T < t) low = mid + 1;
                else high = mid;
            }
            if (low == 0) return samples[0];
            if (low == samples.Count || t - samples[low - 1].T <= samples[low].T - t) return samples[low - 1];
            return samples[low];
        }

        public static List<Sample> Load(Store db, long start, long end)
        {
            return db.Rows("SELECT * FROM samples WHERE t BETWEEN ? AND ? ORDER BY t", start, end)
                .Select(x => new Sample(x)).ToList();
        }
    }

    sealed class Incident
    {
        public string Key, Detail, Src, Category;
        public long T;
        public string Stamp { get { return Env.Local(T).ToString("MM-dd   HH:mm:ss"); } }
        public string Title { get; set; }
        public string Kind { get; set; }
        public string Label { get { return Display(Kind); } }

        public static string Display(string kind)
        {
            if (!Env.Chinese) return kind;
            switch (kind)
            {
                case "All": return "全部";
                case "Marker": return "标记";
                case "System": return "系统";
                case "Load": return "负载";
                case "Hardware": return "硬件";
                case "Apps": return "应用";
                case "Network": return "网络";
                case "Storage": return "存储";
                case "Power": return "启停";
                case "Recorder": return "记录";
                default: return kind;
            }
        }

        public string Color
        {
            get
            {
                switch (Kind)
                {
                    case "System": case "Hardware": return "#FF968E";
                    case "Marker": return "#54E1BC";
                    case "Apps": return "#CCA8FF";
                    case "Network": return "#89B5FF";
                    case "Storage": case "Load": return "#FFC687";
                    default: return "#9EB4CF";
                }
            }
        }
        public Incident(string[] x)
        {
            Key = x[0]; T = long.Parse(x[1]); Kind = x[2]; Title = x[3]; Detail = x[4]; Src = x[5]; Category = x[6];
        }
        public static List<Incident> Load(Store db, long start, long end)
        {
            return db.Rows("SELECT * FROM events WHERE t BETWEEN ? AND ? ORDER BY t DESC, rowid DESC", start, end)
                .Select(x => new Incident(x)).ToList();
        }

        // Do not select a post-reboot sample when no earlier boot boundary is known.
        public long BeforeRestart(Store db)
        {
            long end = T;
            if (Category == "restart" || Category == "bugcheck")
            {
                var boot = db.One("SELECT max(t) FROM events WHERE category='boot' AND t BETWEEN ? AND ?", T - 1800000, T + 5000);
                if (!long.TryParse(boot, out end)) return 0;
            }
            else if (Category != "boot" && Category != "shutdown-estimate") return 0;
            long result;
            return long.TryParse(db.One("SELECT max(t) FROM samples WHERE t < ?", end), out result) ? result : 0;
        }
    }
}
