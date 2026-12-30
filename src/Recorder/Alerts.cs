using System;
using System.Collections.Generic;

namespace WinBlackBox
{
    // Count consecutive matches. Keep a saturated counter until the signal recovers.
    sealed class Alerts
    {
        const int Threshold = 3;
        readonly Dictionary<string, int> streak = new Dictionary<string, int>();
        public void Reset()
        {
            streak.Clear();
        }

        void Check(Store db, long t, string id, bool active, string title, string detail)
        {
            int count;
            streak.TryGetValue(id, out count);
            if (!active)
                count = 0;
            else if (count < Threshold && ++count == Threshold)
                db.Event(t, "Load", title, detail, category: id);
            streak[id] = count;
        }

        public void Evaluate(Store db, long time, double[] v, string cpu, string memory, string disks)
        {
            string prefix = Env.L("Three consecutive samples. ", "连续 3 次采样。");
            Check(db, time, "cpu", v[Metric.Cpu] >= 95, Env.L("Sustained CPU ≥ 95%", "CPU 持续 ≥ 95%"), prefix + "\n" + cpu);
            Check(db, time, "memory", v[Metric.Ram] >= 92 || v[Metric.Commit] >= 95, Env.L("Memory pressure", "内存压力较高"), prefix + Env.L("Physical memory ≥ 92% or commit ≥ 95%.", "物理内存使用率 ≥ 92% 或提交率 ≥ 95%。") + "\n" + memory);
            Check(db, time, "disk", v[Metric.Latency] >= 50, Env.L("Disk latency ≥ 50 ms", "磁盘平均响应 ≥ 50 ms"), prefix + "\n" + disks);
            Check(db, time, "gateway", v[Metric.Ping] < 0, Env.L("No gateway reply", "网关连续 3 次未响应"), prefix + Env.L("Gateway missing, ICMP filtered or timed out.", "包括无可用网关、ICMP 被过滤或超时。不能单独证明外网中断。"));
            Check(db, time, "delay", v[Metric.Ping] >= 80, Env.L("Gateway RTT ≥ 80 ms", "网关延迟 ≥ 80 ms"), prefix);
            Check(db, time, "gpu", v[Metric.GpuTemp] >= 85, Env.L("GPU temperature ≥ 85 °C", "GPU 温度 ≥ 85 °C"), prefix + Env.F(v[Metric.GpuTemp], " °C"));
            Check(db, time, "heat", v[Metric.CpuTemp] >= 95, Env.L("CPU temperature ≥ 95 °C", "CPU 温度 ≥ 95 °C"), prefix + Env.F(v[Metric.CpuTemp], " °C"));
            Check(db, time, "dpc", v[Metric.Dpc] >= 10, Env.L("DPC time ≥ 10%", "DPC 占用 ≥ 10%"), prefix + Env.F(v[Metric.Dpc], "%"));
        }
    }
}
