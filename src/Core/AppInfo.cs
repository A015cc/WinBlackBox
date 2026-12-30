using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

[assembly: AssemblyProduct("WinBlackBox")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]
[assembly: AssemblyInformationalVersion("0.1.0")]
[assembly: AssemblyCopyright("Copyright (c) 2026 WinBlackBox contributors")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace WinBlackBox
{
    static class Env
    {
        public const string Product = "WinBlackBox";
        public const string Recorder = "WinBlackBox.Recorder.exe";
        public const string Viewer = "WinBlackBox.exe";
        public const string StopName = @"Local\WinBlackBox.Stop.v1";
        public const string MutexName = @"Local\WinBlackBox.Recorder.v1";
        public const int IntervalMs = 5000;
        public const int GapMs = 3 * IntervalMs;
        public const int SampleDays = 14;
        public const int EventDays = 30;
        public const int EventLimit = 20000;
        public const long DayMs = 86400000L;
        public static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string Root = ResolveRoot();
        public static readonly string Data = Path.Combine(Root, "data");
        public static readonly string Reports = Path.Combine(Root, "reports");
        public static readonly string Db = Path.Combine(Data, "history.sqlite");

        static string ResolveRoot()
        {
#if TEST
            return Path.Combine(Home, "fixture");
#else
            // The flag travels with an extracted portable build. Never guess drive letters.
            if (File.Exists(Path.Combine(Home, "portable.flag"))) return Home;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Product);
#endif
        }

        public static readonly bool Chinese = SelectLanguage();
        static bool SelectLanguage()
        {
            var choice = Environment.GetEnvironmentVariable("WINBLACKBOX_LANG");
            if (choice == "en" || choice == "zh") return choice == "zh";
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        }
        public static string L(string en, string zh) { return Chinese ? zh : en; }

        public static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); } }
        public static DateTime Local(long t) { return DateTimeOffset.FromUnixTimeMilliseconds(t).LocalDateTime; }
        public static long Time(DateTime t) { return new DateTimeOffset(t).ToUnixTimeMilliseconds(); }
        public static double D(string s)
        {
            double d;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : double.NaN;
        }
        public static string F(double x, string suffix = "", string fmt = "0.#")
        {
            return double.IsNaN(x) || double.IsInfinity(x) ? "—" : x.ToString(fmt, CultureInfo.InvariantCulture) + suffix;
        }

        public static void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(Data);
                string path = Path.Combine(Data, "recorder.log");
                if (File.Exists(path) && new FileInfo(path).Length > 524288)
                {
                    File.Copy(path, path + ".old", true);
                    File.WriteAllText(path, "");
                }
                File.AppendAllText(path, DateTime.Now.ToString("s") + " " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch (IOException) { /* Logging must survive a full or detached disk. */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
