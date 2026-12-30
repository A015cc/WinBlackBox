using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Text;

namespace WinBlackBox
{
    static class Tests
    {
        static int passed;
        internal static void Check(bool success, string message)
        {
            if (!success) throw new Exception("FAILED: " + message);
            Console.WriteLine("OK  " + message);
            passed++;
        }

        // In this child process, leave the connection and transaction open on purpose.
        static void ExitWithUncommittedData()
        {
            var db = new Store(true);
            db.Event(Env.Now, "Marker", "kept", "", key: "committed");
            db.Rows("BEGIN IMMEDIATE");
            db.Event(Env.Now, "Marker", "pending", "", key: "pending");
            Environment.Exit(9);
        }

        static void CheckDatabase()
        {
            using (var process = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--interrupt")
                { UseShellExecute = false, CreateNoWindow = true }))
            {
                Check(process.WaitForExit(15000) && process.ExitCode == 9, "interrupted writer");
            }
            using (var db = new Store(true))
            {
                Check(db.One("PRAGMA integrity_check") == "ok", "database integrity");
                Check(db.One("SELECT count(*) FROM events WHERE k='committed'") == "1" &&
                      db.One("SELECT count(*) FROM events WHERE k='pending'") == "0", "WAL commit and rollback");
                long t = Env.Now;
                db.Event(t, "Marker", "O'Brien 的记录", "", key: "one");
                db.Event(t + 1, "Marker", "duplicate", "", key: "one");
                Check(db.One("SELECT title FROM events WHERE k=?", "one") == "O'Brien 的记录", "Unicode, quotes and duplicate keys");
                db.Event(t - 31L * Env.DayMs, "Apps", "old", "", key: "expired");
                db.Rows("INSERT INTO samples(t) VALUES(?)", t - 15L * Env.DayMs);
                db.Trim();
                Check(db.One("SELECT count(*) FROM events WHERE k='expired'") == "0" &&
                      db.One("SELECT count(*) FROM samples") == "0", "14 and 30 day retention");

                var values = Enumerable.Repeat(double.NaN, Metric.Count).ToArray();
                values[Metric.Cpu] = 25.5;
                values[Metric.Ping] = -1;
                Sample.Save(db, t - 10000, values, "   =demo", "App, \"quoted\"\nline", "Fake disk", "Demo");
                Sample.Save(db, t, values, "", "", "", "");
                var samples = Sample.Load(db, t - 10000, t);
                Check(samples.Count == 2 && double.IsNaN(samples[0].V[Metric.Gpu]) && samples[0].V[Metric.Cpu] == 25.5,
                    "sample round trip with missing GPU data");
                Check(Sample.Nearest(samples, t - 5000).T == t - 10000 && Sample.Nearest(samples, t - 10).T == t,
                    "nearest sample and stable tie-breaking");
                Check(Sample.Nearest(samples, t + 1).T == t && Sample.Nearest(samples, t - 12000).T == t - 10000,
                    "nearest sample at both range boundaries");
                db.Event(t - 2500, "System", "restart", "", key: "reset", category: "restart");
                var restart = Incident.Load(db, t - 2500, t - 2500).Single();
                Check(restart.BeforeRestart(db) == 0, "unknown boot boundary does not select later samples");
                db.Event(t - 5000, "Power", "any localized label", "", category: "boot");
                Check(restart.BeforeRestart(db) == t - 10000, "last pre-boot sample is language independent");
                string result = Report.Export(db, t - 15000, t, t, null);
                string csv = File.ReadAllText(Path.Combine(result, "samples.csv"));
                Check(csv.Contains("'   =demo") && csv.Contains("App, \"\"quoted\"\"") && (csv.Contains("\"-1.0\"") || csv.Contains("\"-1\"")), "CSV escaping and negative sentinels");
                Check(csv.Split('\n')[0].Split(',').Length == Metric.Count, "CSV column count");
                Check(File.ReadAllText(Path.Combine(result, "summary.txt")).Contains("P95"), "text report");
                var alerts = new Alerts();
                Action<bool> test = active =>
                {
                    values[Metric.Ping] = 1;
                    values[Metric.Cpu] = active ? 98 : 20;
                    alerts.Evaluate(db, t, values, "", "", "");
                };
                test(true); test(true); test(false); test(true); test(true);
                Check(db.One("SELECT count(*) FROM events WHERE category='cpu'") == "0", "transient spikes ignored");
                test(true); test(true); test(true);
                Check(db.One("SELECT count(*) FROM events WHERE category='cpu'") == "1", "one event for sustained load");
                alerts.Reset(); test(true); test(true); test(true);
                Check(db.One("SELECT count(*) FROM events WHERE category='cpu'") == "2", "reset after sampling gap");
                db.Rows(@"WITH RECURSIVE n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<20001)
                    INSERT INTO events(k,t,kind,title) SELECT 'event-'||i, ?, 'Apps','demo' FROM n", t);
                db.Trim();
                Check(db.One("SELECT count(*) FROM events") == Env.EventLimit.ToString(), "event cap with duplicate timestamps");
                db.Rows("DELETE FROM samples");
                db.Rows(@"WITH RECURSIVE n(i) AS (VALUES(0) UNION ALL SELECT i+1 FROM n WHERE i<17279)
                    INSERT INTO samples(t,cpu,ram) SELECT ?-i*5000, i%100, 45 FROM n", t);
                Check(Sample.Load(db, t - Env.DayMs, t).Count == 17280, "24-hour replay");
            }
        }

        static void CheckSensors()
        {
            var v = new double[Metric.Count];
            using (var map = MemoryMappedFile.CreateNew(null, 2048))
            using (var view = map.CreateViewAccessor())
            {
                view.Write(0, 0x53695748);
                view.Write(12, Env.Now / 1000);
                view.Write(32, 64); view.Write(36, 316); view.Write(40, 2);
                for (int i = 0; i < 2; i++)
                {
                    int offset = 64 + i * 316;
                    view.Write(offset, i == 0 ? 1 : 5);
                    byte[] name = Encoding.ASCII.GetBytes(i == 0 ? "CPU Package" : "CPU Package Power");
                    view.WriteArray(offset + 12, name, 0, name.Length);
                    view.Write(offset + 284, 42.0 + i);
                }
                CpuPackage.Decode(view, v);
                Check(v[Metric.CpuTemp] == 42 && v[Metric.CpuPower] == 43, "synthetic CPU readings");
                v[Metric.CpuTemp] = 0;
                view.Write(12, Env.Now / 1000 - 65);
                CpuPackage.Decode(view, v);
                Check(v[Metric.CpuTemp] == 0, "stale temperature ignored");
                view.Write(12, Env.Now / 1000); view.Write(40, int.MaxValue);
                CpuPackage.Decode(view, v);
                Check(v[Metric.CpuTemp] == 0, "malformed sensor header ignored");
            }
            var utc = new DateTime(2026, 4, 10, 23, 58, 12, DateTimeKind.Utc);
            var t = Env.Time(utc);
            byte[] data = new byte[32];
            int[] fields = { 2026, 4, 5, 10, 23, 58, 12, 0 };
            for (int i = 0; i < fields.Length; ++i) BitConverter.GetBytes((ushort)fields[i]).CopyTo(data, 16 + 2 * i);
            Check(Events.ShutdownTime(data, t + 10000, t + 20000) == t, "event 6008 UTC estimate");
            Check(Events.ShutdownTime(new byte[32], t + 10000, t + 20000) == t + 10000, "malformed event fallback");
        }

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                if (!string.Equals(Path.Combine(Env.Home, "fixture"), Env.Root, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Tests require an isolated fixture directory.");
                if (args.Contains("--interrupt")) ExitWithUncommittedData();
                if (File.Exists(Env.Db)) throw new Exception("Use a fresh test directory.");
                CheckDatabase();
                CheckSensors();
                new Dashboard().VerifyWindow();
                Console.WriteLine("{0} checks passed ({1})", passed, Env.Chinese ? "zh" : "en");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
