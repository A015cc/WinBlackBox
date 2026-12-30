using System;
using System.IO;
using System.Windows.Forms;
using System.Threading;
using System.Diagnostics;
using System.Drawing;

namespace WinBlackBox
{
    sealed class Tray : ApplicationContext
    {
        readonly ManualResetEvent quit = new ManualResetEvent(false);
        readonly NotifyIcon icon = new NotifyIcon();
        readonly Thread writer;
        readonly Thread sync;
        readonly EventWaitHandle stop;
        readonly System.Windows.Forms.Timer health = new System.Windows.Forms.Timer();
        long lastGood;
        volatile bool degraded;
        bool exiting;
        void SetStatus()
        {
            if (stop.WaitOne(0))
            {
                ExitThread();
                return;
            }

            long last = Interlocked.Read(ref lastGood);
            string state = last == 0 ? Env.L("Starting", "正在启动") : Env.Now - last > 16000 ? Env.L("Sample overdue", "采样延迟，请查看记录") : degraded ? Env.L("Event sync failed", "性能记录中，系统事件同步异常") : Env.L("Recording  ·  ", "记录中  ·  ") + Env.Local(last).ToString("HH:mm:ss");
            icon.Text = "WinBlackBox  ·  " + state;
        }

        public Tray()
        {
            stop = new EventWaitHandle(false, EventResetMode.AutoReset, Env.StopName);
            icon.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var menu = new ContextMenuStrip();
            menu.Items.Add(Env.L("Open timeline", "查看时间线"), null, (s, e) => Program.Open(Env.Viewer));
            menu.Items.Add(Env.L("Mark now", "标记此刻"), null, (s, e) => Mark());
            menu.Items.Add(Env.L("Open data folder", "打开记录目录"), null, (s, e) => Program.Open(Env.Data));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Env.L("Stop recording and exit", "停止记录并退出"), null, (s, e) => ExitThread());
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += (s, e) => Program.Open(Env.Viewer);
            icon.Text = Env.L("WinBlackBox  ·  Starting", "WinBlackBox  ·  正在启动");
            icon.Visible = true;
            writer = new Thread(Work)
            {
                IsBackground = true,
                Name = "Sampling"
            };
            sync = new Thread(Sync)
            {
                IsBackground = true,
                Name = "Events"
            };
            writer.Start();
            sync.Start();
            health.Interval = 2000;
            health.Tick += (s, e) => SetStatus();
            health.Start();
        }

        void Mark()
        {
            try
            {
                using (var db = new Store())
                    db.Event(Env.Now, "Marker", Env.L("Manual marker", "手动标记"), Env.L("Marked from the tray. Inspect the surrounding samples.", "从托盘标记。请检查前后数分钟的采样。"));
                icon.ShowBalloonTip(2000, Env.L("Marked ", "已标记 ") + DateTime.Now.ToString("HH:mm:ss"), Env.L("Double-click the tray icon and select Marker to review.", "双击托盘图标，选择「标记」查看前后记录。"), ToolTipIcon.Info);
            }
            catch (Exception x)
            {
                Env.Log(x.Message);
                icon.ShowBalloonTip(3000, Env.L("Could not save marker", "标记失败"), x.Message, ToolTipIcon.Warning);
            }
        }

        void Work()
        {
            while (!quit.WaitOne(0))
                try
                {
                    using (var db = new Store(true))
                    using (var sampler = new Sampler())
                    {
                        long now = Env.Now;
                        long prev;
                        if (long.TryParse(db.One("SELECT max(t) FROM samples"), out prev) && now - prev > Env.GapMs)
                            db.Event(now, "Recorder", Env.L("Recording resumed", "恢复记录"), Env.L("Previous sample ", "上次采样 ") + Env.Local(prev).ToString("yyyy-MM-dd HH:mm:ss") + Env.L(". No samples in between.", "。中间时段没有记录。"));
                        db.Event(now, "Recorder", Env.L("Recording started", "开始记录"), Env.L("One sample every five seconds.", "每 5 秒采集一次。"));
                        var sw = Stopwatch.StartNew();
                        long next = 0, maintenance = 0;
                        while (!quit.WaitOne(0))
                        {
                            sampler.Tick(db);
                            Interlocked.Exchange(ref lastGood, Env.Now);
                            if (sw.ElapsedMilliseconds >= maintenance)
                            {
                                db.Trim();
                                maintenance = sw.ElapsedMilliseconds + 3600000;
                            }

                            next += Env.IntervalMs;
                            if (next <= sw.ElapsedMilliseconds)
                                next = sw.ElapsedMilliseconds + Env.IntervalMs;
                            if (quit.WaitOne((int)Math.Max(0, next - sw.ElapsedMilliseconds)))
                                break;
                        }

                        db.Event(Env.Now, "Recorder", Env.L("Recording stopped", "停止记录"), Env.L("The recorder exited normally.", "采集器正常退出。"));
                    }
                }
                catch (Exception x)
                {
                    Env.Log(x.ToString());
                    if (quit.WaitOne(10000))
                        break;
                }
        }

        void Sync()
        {
            long last = 0;
            while (!quit.WaitOne(0))
            {
                try
                {
                    using (var db = new Store())
                    {
                        long start = Env.Now;
                        long span = last == 0 ? Env.EventDays * Env.DayMs : Math.Min(Env.EventDays * Env.DayMs, Math.Max(120000, start - last + 60000));
                        degraded = !Events.Sync(db, span, quit);
                        if (!degraded)
                            last = start;
                    }
                }
                catch (Exception x)
                {
                    degraded = true;
                    Env.Log(x.Message);
                }

                if (quit.WaitOne(60000))
                    break;
            }
        }

        protected override void ExitThreadCore()
        {
            if (exiting)
                return;
            exiting = true;
            health.Stop();
            quit.Set();
            icon.Visible = false;
            icon.Dispose();
            writer.Join(2500);
            sync.Join(1000);
            stop.Dispose();
            base.ExitThreadCore();
        }
    }

    static class Program
    {
        public static void Open(string file)
        {
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Env.Home, file)) { UseShellExecute = true, WorkingDirectory = Env.Home });
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "WinBlackBox");
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            using (var mutex = new Mutex(true, Env.MutexName, out first))
            {
                if (!first)
                    return;
                try
                {
                    using (var db = new Store(true))
                    {
                    }

                    using (var ctx = new Tray())
                        Application.Run(ctx);
                }
                catch (Exception x)
                {
                    Env.Log(x.ToString());
                    MessageBox.Show(x.Message, Env.L("WinBlackBox · Failed to start", "WinBlackBox · 启动失败"));
                }
            }
        }
    }
}
