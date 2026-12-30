using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace WinBlackBox
{
    // Each thread owns one connection. Bind values rather than inserting event text into SQL.
    sealed class Store : IDisposable
    {
        const string Lib = "winsqlite3.dll";
        const CallingConvention C = CallingConvention.Cdecl;
        [DllImport(Lib, CharSet = CharSet.Unicode, CallingConvention = C)]
        static extern int sqlite3_open16(string name, out IntPtr db);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_close(IntPtr db);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Lib, CallingConvention = C)]
        static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(Lib, CharSet = CharSet.Unicode, CallingConvention = C)]
        static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int bytes, out IntPtr st, IntPtr tail);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_bind_parameter_count(IntPtr st);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_bind_int64(IntPtr st, int n, long value);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_bind_double(IntPtr st, int n, double value);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_bind_null(IntPtr st, int n);
        [DllImport(Lib, CharSet = CharSet.Unicode, CallingConvention = C)]
        static extern int sqlite3_bind_text16(IntPtr st, int n, string value, int bytes, IntPtr destructor);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_step(IntPtr st);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_finalize(IntPtr st);
        [DllImport(Lib, CallingConvention = C)]
        static extern int sqlite3_column_count(IntPtr st);
        [DllImport(Lib, CallingConvention = C)]
        static extern IntPtr sqlite3_column_text16(IntPtr st, int i);

        IntPtr handle;
        public Store(bool initialize = false)
        {
            Directory.CreateDirectory(Env.Data);
            if (sqlite3_open16(Env.Db, out handle) != 0)
            {
                Dispose();
                throw new IOException(Env.L("Cannot open history ", "无法打开记录库 ") + Env.Db);
            }
            try
            {
                sqlite3_busy_timeout(handle, 3500);
                if (initialize)
                {
                    Rows("PRAGMA journal_mode=WAL");
                    Initialize();
                }
                Rows("PRAGMA synchronous=FULL");
                Rows("PRAGMA wal_autocheckpoint=256");
            }
            catch { Dispose(); throw; }
        }

        void Initialize()
        {
            var version = One("PRAGMA user_version");
            if (version == "1") return;
            if (version != "0") throw new IOException(Env.L("Unsupported database version ", "不支持的数据库版本 ") + version);
            Transaction(() =>
            {
                Rows(@"CREATE TABLE IF NOT EXISTS samples(
                    t INTEGER PRIMARY KEY, cpu REAL, ram REAL, avail REAL, commitpct REAL,
                    gpu REAL, gtemp REAL, gpower REAL, vram REAL, ctemp REAL, cpower REAL,
                    rd REAL, wr REAL, lat REAL, busy REAL, rx REAL, tx REAL, ping REAL,
                    tcp REAL, retrans REAL, topcpu TEXT, topmem TEXT, disks TEXT, nic TEXT,
                    systemfree REAL, datafree REAL, interval REAL, dpc REAL)");
                Rows(@"CREATE TABLE IF NOT EXISTS events(
                    k TEXT PRIMARY KEY, t INTEGER, kind TEXT, title TEXT, detail TEXT, src TEXT, category TEXT)");
                Rows("CREATE INDEX IF NOT EXISTS etime ON events(t)");
                Rows("PRAGMA user_version=1");
            });
        }

        void Bind(IntPtr st, int index, object arg)
        {
            int code;
            if (arg == null) code = sqlite3_bind_null(st, index);
            else if (arg is double)
            {
                double x = (double)arg;
                code = double.IsNaN(x) || double.IsInfinity(x) ? sqlite3_bind_null(st, index) : sqlite3_bind_double(st, index, x);
            }
            else if (arg is long || arg is int) code = sqlite3_bind_int64(st, index, Convert.ToInt64(arg));
            else
            {
                // SQLITE_TRANSIENT copies the marshalled string before the P/Invoke returns.
                string value = Convert.ToString(arg, CultureInfo.InvariantCulture).Replace("\0", "");
                code = sqlite3_bind_text16(st, index, value, -1, new IntPtr(-1));
            }
            if (code != 0) throw Error();
        }

        public List<string[]> Rows(string sql, params object[] args)
        {
            if (handle == IntPtr.Zero) throw new ObjectDisposedException("Store");
            IntPtr st;
            if (sqlite3_prepare16_v2(handle, sql, -1, out st, IntPtr.Zero) != 0) throw Error();
            try
            {
                if (sqlite3_bind_parameter_count(st) != args.Length) throw new ArgumentException("SQLite parameter count mismatch");
                for (int i = 0; i < args.Length; i++) Bind(st, i + 1, args[i]);
                var rows = new List<string[]>();
                int rc, count = sqlite3_column_count(st);
                while ((rc = sqlite3_step(st)) == 100)
                {
                    var row = new string[count];
                    for (int i = 0; i < count; i++) row[i] = Marshal.PtrToStringUni(sqlite3_column_text16(st, i));
                    rows.Add(row);
                }
                if (rc != 101) throw Error();
                return rows;
            }
            finally { sqlite3_finalize(st); }
        }

        public string One(string sql, params object[] args)
        {
            var rows = Rows(sql, args);
            return rows.Count > 0 ? rows[0][0] : null;
        }

        public void Transaction(Action action)
        {
            Rows("BEGIN IMMEDIATE");
            try { action(); Rows("COMMIT"); }
            catch { Rows("ROLLBACK"); throw; }
        }

        public void Event(long t, string kind, string title, string detail, string src = Env.Product, string key = null, string category = "")
        {
            Rows("INSERT OR IGNORE INTO events VALUES(?,?,?,?,?,?,?)",
                key ?? Guid.NewGuid().ToString("N"), t, kind, title, detail, src, category);
        }

        public void Trim()
        {
            long now = Env.Now;
            Rows("DELETE FROM samples WHERE t < ?", now - Env.SampleDays * Env.DayMs);
            Rows("DELETE FROM events WHERE t < ?", now - Env.EventDays * Env.DayMs);
            Rows("DELETE FROM events WHERE rowid IN (SELECT rowid FROM events ORDER BY t DESC, rowid DESC LIMIT -1 OFFSET ?)", Env.EventLimit);
        }

        Exception Error() { return new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(handle))); }
        public void Dispose()
        {
            if (handle != IntPtr.Zero) { sqlite3_close(handle); handle = IntPtr.Zero; }
        }
    }
}
