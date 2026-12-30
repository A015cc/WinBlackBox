using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace WinBlackBox
{
    sealed class PerformanceCounters : IDisposable
    {
        IntPtr q;
        Dictionary<string, IntPtr> handles = new Dictionary<string, IntPtr>();
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArray(IntPtr h, uint fmt, ref uint size, out uint count, IntPtr data);
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr h, uint fmt, IntPtr type, out Value val);
        [StructLayout(LayoutKind.Sequential)]
        struct Value
        {
            public uint status;
            public double v;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Item
        {
            public IntPtr name;
            public Value val;
        }

        void Add(string id, string path)
        {
            IntPtr h;
            uint r = PdhAddEnglishCounter(q, path, IntPtr.Zero, out h);
            if (r == 0)
                handles[id] = h;
            else
                Env.Log("PDH " + path + " " + r);
        }

        public PerformanceCounters()
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out q) != 0)
                return;
            const string disk = @"\PhysicalDisk(*)\";
            Add("read", disk + "Disk Read Bytes/sec");
            Add("write", disk + "Disk Write Bytes/sec");
            Add("lat", disk + "Avg. Disk sec/Transfer");
            Add("idle", disk + "% Idle Time");
            Add("tcp", @"\TCPv4\Connections Established");
            Add("rt", @"\TCPv4\Segments Retransmitted/sec");
            Add("commit", @"\Memory\% Committed Bytes In Use");
            Add("dpc", @"\Processor(_Total)\% DPC Time");
            Collect();
        }

        public bool Collect()
        {
            return q != IntPtr.Zero && PdhCollectQueryData(q) == 0;
        }

        public double Get(string id)
        {
            IntPtr h;
            Value v;
            return handles.TryGetValue(id, out h) && PdhGetFormattedCounterValue(h, 0x200, IntPtr.Zero, out v) == 0 && v.status < 2 ? v.v : double.NaN;
        }

        Dictionary<string, double> Many(string id)
        {
            var a = new Dictionary<string, double>();
            IntPtr h;
            uint size = 0, n;
            if (!handles.TryGetValue(id, out h))
                return a;
            PdhGetFormattedCounterArray(h, 0x200, ref size, out n, IntPtr.Zero);
            if (size == 0 || size > 1048576)
                return a;
            IntPtr p = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(h, 0x200, ref size, out n, p) != 0)
                    return a;
                int width = Marshal.SizeOf(typeof(Item));
                for (int i = 0; i < n && ((i + 1) * width) <= size; i++)
                {
                    var x = (Item)Marshal.PtrToStructure(IntPtr.Add(p, i * width), typeof(Item));
                    if (x.val.status < 2)
                        a[Marshal.PtrToStringUni(x.name)] = x.val.v;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(p);
            }

            return a;
        }

        static double Val(Dictionary<string, double> a, string name)
        {
            return a.ContainsKey(name) ? a[name] : double.NaN;
        }

        public string Disk(double[] v)
        {
            var rd = Many("read");
            var wr = Many("write");
            var lat = Many("lat");
            var idle = Many("idle");
            var lines = new List<string>();
            v[Metric.Read] = Val(rd, "_Total") / 1048576;
            v[Metric.Write] = Val(wr, "_Total") / 1048576;
            foreach (string name in rd.Keys.Union(wr.Keys).Union(idle.Keys).Where(s => s != "_Total").OrderBy(s => s))
            {
                double b = Math.Min(100, Math.Max(0, 100 - Val(idle, name))), l = 1000 * Val(lat, name);
                if (!double.IsNaN(l) && (double.IsNaN(v[Metric.Latency]) || l > v[Metric.Latency]))
                    v[Metric.Latency] = l;
                if (!double.IsNaN(b) && (double.IsNaN(v[Metric.Busy]) || b > v[Metric.Busy]))
                    v[Metric.Busy] = b;
                lines.Add(name + "   " + Env.F(b, "%") + "   " + Env.F(l, " ms", "0.00") + Env.L("   R ", "   读 ") + Env.F(Val(rd, name) / 1048576, "", "0.00") + Env.L("  W ", "  写 ") + Env.F(Val(wr, name) / 1048576, " MiB/s", "0.00"));
            }

            return string.Join("\n", lines);
        }

        public void Dispose()
        {
            if (q != IntPtr.Zero)
                PdhCloseQuery(q);
        }
    }
}
