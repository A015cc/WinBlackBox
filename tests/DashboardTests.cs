using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WinBlackBox
{
    // Compiled only into Tests.exe. The fixture never queries sensors or Windows event logs.
    sealed partial class Dashboard
    {
        static double Peak(int i, int center, double width)
        {
            return Math.Exp(-Math.Pow((i - center) / width, 2));
        }

        void FillTimeline()
        {
            var rng = new Random(2084);
            string process = "Renderer.exe   24.3%\nEditor.exe   5.6%\nMixer.exe   1.2%";
            string memory = "Editor.exe   2,340 MiB\nRenderer.exe   1,265 MiB\nBrowser.exe   480 MiB";
            string disks = "0 C:    12%      0.21 ms     R  22.00   W  8.45 MiB/s\n1 D:      3%      0.42 ms     R    0.80   W  0.40 MiB/s";
            db.Transaction(() =>
            {
                for (int i = 0; i <= 120; ++i)
                {
                    double busy = Peak(i, 40, 9) + Peak(i, 88, 13);
                    var v = new double[Metric.Count];
                    v[Metric.Cpu] = Math.Min(100, 22 + 9 * Math.Cos(0.32 * i) + 52 * busy + 14 * rng.NextDouble());
                    v[Metric.Gpu] = Math.Min(100, 6 + 70 * Peak(i, 40, 13) + 80 * Peak(i, 90, 16) + 12 * rng.NextDouble());
                    v[Metric.Ram] = 41 + 0.16 * i + 3 * Math.Sin(i / 17.0) + rng.NextDouble();
                    v[Metric.Available] = 32 * (1 - v[Metric.Ram] / 100);
                    v[Metric.Commit] = v[Metric.Ram] + 11;
                    v[Metric.Dpc] = 0.4 + 1.2 * rng.NextDouble();
                    v[Metric.GpuTemp] = 47 + 20 * busy;
                    v[Metric.GpuPower] = 38 + 2.1 * v[Metric.Gpu];
                    v[Metric.Vram] = 2330 + 1400 * busy;
                    v[Metric.CpuTemp] = 52 + 22 * busy;
                    v[Metric.CpuPower] = 36 + 1.1 * v[Metric.Cpu];
                    v[Metric.Read] = 22.8;
                    v[Metric.Write] = 8.85;
                    v[Metric.Latency] = 0.42 + 70 * Peak(i, 89, 4);
                    v[Metric.Busy] = 12;
                    v[Metric.Receive] = 0.84;
                    v[Metric.Send] = 0.22;
                    v[Metric.Ping] = 2 + (i % 3) + Math.Round(45 * Peak(i, 38, 7));
                    v[Metric.Connections] = 84;
                    v[Metric.Retransmits] = 2;
                    v[Metric.SystemFree] = 193;
                    v[Metric.DataFree] = 282;
                    v[Metric.Interval] = 5;
                    Sample.Save(db, previewTime - (120 - i) * Env.IntervalMs, v, process, memory, disks, "Ethernet");
                }
                db.Event(previewTime - 125000, "Marker", Env.L("Manual marker", "手动标记"), "");
                db.Event(previewTime - 145000, "Load", Env.L("Disk latency ≥ 50 ms", "磁盘平均响应 ≥ 50 ms"), "");
                db.Event(previewTime - 320000, "Apps", Env.L("Editor.exe stopped responding", "Editor.exe 无响应"), "");
                db.Event(previewTime - 425000, "Network", Env.L("DNS timeout", "DNS 查询超时"), "");
                db.Event(previewTime - 1100000, "Power", Env.L("Resumed from sleep", "从睡眠恢复"), "");
                db.Event(previewTime - 2000000, "Hardware", Env.L("Display driver recovered", "显示驱动恢复响应"), "");
                db.Event(previewTime - 3000000, "Recorder", Env.L("Recording started", "开始记录"), "");
                db.Event(previewTime - 3050000, "Power", Env.L("Windows started", "Windows 启动"), "", category: "boot");
                db.Event(previewTime - 3800000, "System", Env.L("Unexpected shutdown", "上次意外关机"), "");
            });
        }

        void Screenshot()
        {
            w.UpdateLayout();
            Draw();
            w.UpdateLayout();
            FrameworkElement content = (FrameworkElement)w.Content;
            var bmp = new RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var bg = new DrawingVisual();
            using (var c = bg.RenderOpen())
                c.DrawRectangle(w.Background, null, new Rect(0, 0, w.ActualWidth, w.ActualHeight));
            bmp.Render(bg);
            bmp.Render(content);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(Path.Combine(Env.Home, "dashboard.png"))) enc.Save(fs);
        }

        public void VerifyWindow()
        {
            preview = true;
            previewTime = Env.Time(new DateTime(2026, 4, 12, 20, 42, 0, DateTimeKind.Local));
            CreateWindow();
            w.Width = 1260;
            w.Height = 846;
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = ResizeMode.NoResize;
            w.ShowInTaskbar = false;
            w.ShowActivated = false;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -10000;
            w.Top = -10000;
            Exception failure = null;
            using (db = new Store(true))
            {
                db.Rows("DELETE FROM samples");
                db.Rows("DELETE FROM events");
                FillTimeline();
                Setup();
                Refresh(true);
                w.Loaded += (s, e) => w.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        Tests.Check(samples.Count == 121 && all.Count == 9, "timeline with deterministic sample data");
                        Tests.Check(C<Button>("Mark").Content.ToString() == Env.L("＋  Mark now", "＋  标记此刻"), "localized WPF controls");
                        Screenshot();
                        search.Text = "Editor.exe";
                        Tests.Check(events.Items.Count == 1, "timeline filter");
                        search.Clear();
                        events.SelectedItem = all.First(x => x.Kind == "System");
                        Tests.Check(selected != null && samples.Count == 0 && C<TextBlock>("Cpu").Text == "—", "no invented data outside sample range");
                        events.SelectedItem = all.First(x => x.Kind == "Marker");
                        Tests.Check(selected.Kind == "Marker" && samples.Count > 0, "marker navigation");
                        foreach (int range in ranges)
                        {
                            minutes = range;
                            Refresh(true);
                            for (int i = 0; i < indices.Length; i++) { chart = i; Draw(); }
                        }
                        Tests.Check(plot.Children.Count > 0, "six charts and four time ranges");
                        w.Width = 980; w.Height = 660; w.UpdateLayout();
                        Tests.Check(plot.ActualWidth > 300, "compact layout");
                        Mark();
                        Tests.Check(selected.Kind == "Marker" && all.Count == 10, "add and select a marker");
                    }
                    catch (Exception ex) { failure = ex; }
                    finally { w.Close(); }
                }), DispatcherPriority.ApplicationIdle);
                w.ShowDialog();
            }
            if (failure != null) throw failure;
        }
    }
}
