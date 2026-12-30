using System;
using System.Runtime.InteropServices;

namespace WinBlackBox
{
    sealed class NvidiaGpu : IDisposable
    {
        const string Nv = "nvml.dll";
        [DllImport(Nv, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlInit_v2();
        [DllImport(Nv, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlShutdown();
        [DllImport(Nv, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr d);
        [DllImport(Nv, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetUtilizationRates(IntPtr d, out Rates rates);
        [DllImport(Nv, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetTemperature(IntPtr d, uint type, out uint temp);
        [DllImport(Nv, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetPowerUsage(IntPtr d, out uint mw);
        [DllImport(Nv, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetMemoryInfo(IntPtr d, out Mem m);
        [StructLayout(LayoutKind.Sequential)]
        struct Rates
        {
            public uint gpu, mem;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Mem
        {
            public ulong total, free, used;
        }

        bool init;
        long retry;
        IntPtr d;
        public void Read(double[] v)
        {
            if (Env.Now < retry)
                return;
            try
            {
                if (!init)
                {
                    retry = Env.Now + 60000;
                    if (nvmlInit_v2() != 0)
                        return;
                    init = true;
                    retry = 0;
                }

                if (d == IntPtr.Zero && nvmlDeviceGetHandleByIndex_v2(0, out d) != 0)
                {
                    Dispose();
                    retry = Env.Now + 60000;
                    return;
                }

                Rates r;
                uint x;
                Mem m;
                if (nvmlDeviceGetUtilizationRates(d, out r) == 0)
                    v[Metric.Gpu] = r.gpu;
                if (nvmlDeviceGetTemperature(d, 0, out x) == 0)
                    v[Metric.GpuTemp] = x;
                if (nvmlDeviceGetPowerUsage(d, out x) == 0)
                    v[Metric.GpuPower] = x / 1000.0;
                if (nvmlDeviceGetMemoryInfo(d, out m) == 0)
                    v[Metric.Vram] = m.used / 1048576.0;
                if (double.IsNaN(v[Metric.Gpu]) && double.IsNaN(v[Metric.GpuTemp]))
                {
                    Dispose();
                    retry = Env.Now + 60000;
                }
            }
            catch (Exception ex)
            {
                retry = Env.Now + 300000;
                Env.Log("NVML " + ex.Message);
            }
        }

        public void Dispose()
        {
            if (init)
            {
                nvmlShutdown();
                init = false;
                d = IntPtr.Zero;
            }
        }
    }
}
