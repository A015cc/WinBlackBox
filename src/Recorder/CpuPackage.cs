using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace WinBlackBox
{
    static class CpuPackage
    {
        static long retry;
        public static void Read(double[] v)
        {
            if (Env.Now < retry)
                return;
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(@"Global\HWiNFO_SENS_SM2", MemoryMappedFileRights.Read))
                using (var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    Decode(view, v);
                }
            }
            catch (FileNotFoundException)
            {
                retry = Env.Now + 30000;
            }
            catch (Exception e)
            {
                retry = Env.Now + 300000;
                Env.Log("HWiNFO " + e.Message);
            }
        }

        internal static void Decode(MemoryMappedViewAccessor a, double[] v)
        {
            // Accept packed and naturally aligned HWiNFO shared headers. Reject stale or malformed snapshots.
            if (a.Capacity < 48 || a.ReadUInt32(0) != 0x53695748)
                return;
            foreach (int start in new[]
            {
                12,
                16
            })
            {
                long stamp = a.ReadInt64(start);
                if (Math.Abs(Env.Now / 1000.0 - stamp) > 30)
                    continue;
                long off = a.ReadUInt32(start + 20), size = a.ReadUInt32(start + 24), n = a.ReadUInt32(start + 28);
                if (off < 44 || size < 316 || size > 8192 || n > 50000 || off + size * n > a.Capacity)
                    continue;
                byte[] buf = new byte[128];
                for (long j = 0; j < n; j++)
                {
                    long p = off + size * j;
                    int type = a.ReadInt32(p);
                    if (type != 1 && type != 5)
                        continue;
                    a.ReadArray(p + 12, buf, 0, 128);
                    string label = Encoding.ASCII.GetString(buf).Split('\0')[0].Trim();
                    double x = a.ReadDouble(p + 284);
                    if (type == 1 && label == "CPU Package" && x > 0 && x < 150)
                        v[Metric.CpuTemp] = x;
                    if (type == 5 && label == "CPU Package Power" && x >= 0 && x < 1000)
                        v[Metric.CpuPower] = x;
                }

                return;
            }
        }
    }
}
