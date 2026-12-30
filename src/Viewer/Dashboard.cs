using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace WinBlackBox
{
    sealed partial class Dashboard
    {
        Window w;
        Store db;
        Canvas plot;
        ListBox events;
        TextBox search, when;
        DispatcherTimer timer = new DispatcherTimer();
        List<Incident> all = new List<Incident>();
        List<Sample> samples = new List<Sample>();
        Incident selected;
        int minutes = 10, chart = 0;
        bool live = true, binding = false, preview = false;
        long anchor, left, right, focus, lastEventSync, prior;
        long previewTime = 0;
        string filter = "All", signature = "";
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", entry = Env.Product;
        static readonly string recorder = Path.Combine(Env.Home, Env.Recorder);
        static readonly string runCmd = "\"" + recorder + "\"";
        static readonly string[] colors = { "#54E1BC", "#82AEFF", "#D4A8FF", "#F4C683" };
        static readonly int[][] indices =
        {
            new[] { Metric.Cpu, Metric.Gpu, Metric.Ram, Metric.Dpc },
            new[] { Metric.GpuTemp, Metric.CpuTemp },
            new[] { Metric.Read, Metric.Write },
            new[] { Metric.Latency, Metric.Ping },
            new[] { Metric.Receive, Metric.Send },
            new[] { Metric.Connections, Metric.Retransmits }
        };
        static readonly string[][] names =
        {
            new[] { "CPU", "GPU", Env.L("Memory", "内存"), "DPC" },
            new[] { "GPU", "CPU" },
            new[] { Env.L("Read", "读取"), Env.L("Write", "写入") },
            new[] { Env.L("Slowest disk", "最慢盘平均"), Env.L("Gateway", "网关") },
            new[] { Env.L("Receive", "接收"), Env.L("Send", "发送") },
            new[] { Env.L("TCPv4 connections", "TCPv4 连接"), Env.L("Retransmits/s", "重传段/秒") }
        };
        static readonly string[] units = { "%", " °C", " MiB/s", " ms", " MiB/s", "" };
        static readonly string[] cats = { "All", "Marker", "System", "Load", "Hardware", "Apps", "Network", "Storage", "Power", "Recorder" };

        static Brush B(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        T C<T>(string id)
            where T : class
        {
            return (T)w.FindName(id);
        }

        void Text(string id, string val)
        {
            C<TextBlock>(id).Text = val;
        }

        void Click(string name, Action a)
        {
            C<Button>(name).Click += (s, e) => Safe(a);
        }

        void Safe(Action a)
        {
            try
            {
                a();
            }
            catch (Exception ex)
            {
                Env.Log(ex.ToString());
                if (preview)
                    throw;
                MessageBox.Show(w, ex.Message, Env.Product);
            }
        }

        static void Open(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Env.Home });
        }

        static bool Running()
        {
            EventWaitHandle h;
            if (!EventWaitHandle.TryOpenExisting(Env.StopName, out h))
                return false;
            h.Dispose();
            return true;
        }

        static void Start()
        {
            if (!Running())
                Process.Start(new ProcessStartInfo(recorder) { UseShellExecute = false, WorkingDirectory = Env.Home, WindowStyle = ProcessWindowStyle.Hidden });
        }

        void Startup()
        {
            var toggle = C<CheckBox>("Startup");
            using (var k = Registry.CurrentUser.OpenSubKey(run))
            {
                string value = k == null ? null : k.GetValue(entry) as string;
                toggle.IsChecked = value == runCmd;
                if (value != null && value != runCmd)
                {
                    toggle.IsEnabled = false;
                    toggle.ToolTip = Env.L("This sign-in entry belongs to another location.", "同名启动项已被其他路径使用，未修改。");
                }
            }

            toggle.Click += (s, e) => Safe(() =>
            {
                bool on = toggle.IsChecked == true;
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(run))
                    {
                        string prev = k.GetValue(entry) as string;
                        if (prev != null && prev != runCmd)
                            throw new IOException(Env.L("A different sign-in entry already exists.", "已有同名启动项，未改动。"));
                        if (on)
                            k.SetValue(entry, runCmd);
                        else
                            k.DeleteValue(entry, false);
                        if ((k.GetValue(entry) as string == runCmd) != on)
                            throw new IOException(Env.L("Could not verify the new setting.", "写入后检查失败。"));
                    }
                }
                catch
                {
                    toggle.IsChecked = !on;
                    throw;
                }
            });
        }

        void Buttons(string panel, string[] values, Action<int> clicked, double px)
        {
            var p = C<Panel>(panel);
            int i = 0;
            foreach (string value in values)
            {
                int n = i++;
                var b = new Button
                {
                    Content = value,
                    Padding = new Thickness(px, 5, px, 5),
                    Margin = new Thickness(0, 0, 5, 4),
                    FontSize = 12
                };
                b.Click += (s, e) => Safe(() => clicked(n));
                p.Children.Add(b);
            }
        }

        void Highlight(string panel, int index)
        {
            int i = 0;
            foreach (Button b in C<Panel>(panel).Children)
            {
                bool active = i++ == index;
                b.Background = B(active ? "#21504F" : "#213249");
                b.Foreground = B(active ? "#71F2CE" : "#B9CBE1");
            }
        }

        int[] ranges =
        {
            10,
            60,
            360,
            1440
        };
        void Setup()
        {
            plot = C<Canvas>("Plot");
            events = C<ListBox>("Events");
            search = C<TextBox>("Search");
            when = C<TextBox>("When");
            if (!preview)
                Startup();
            Click("Start", () =>
            {
                Start();
                Text("Status", Env.L("Starting…", "正在启动…"));
            });
            Click("Folder", () => Open(Env.Root));
            Click("Export", () =>
            {
                string p = Report.Export(db, left, right, focus, selected);
                Open(p);
            });
            Click("Mark", Mark);
            Click("Prior", () =>
            {
                minutes = 10;
                Navigate(prior);
            });
            Click("Live", () =>
            {
                live = true;
                Clear();
                Refresh(true);
            });
            Click("Prev", () => Navigate((left + right) / 2 - minutes * 30000L));
            Click("Next", () => Navigate(Math.Min(Env.Now, (left + right) / 2 + minutes * 30000L)));
            Click("Go", Go);
            when.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    Safe(Go);
                }
            };
            Buttons("Filters", cats.Select(Incident.Display).ToArray(), i =>
            {
                filter = cats[i];
                Bind();
            }, 9);
            Buttons("Ranges", new[] { Env.L("10 min", "10 分"), Env.L("1 h", "1 小时"), Env.L("6 h", "6 小时"), Env.L("24 h", "24 小时") }, i =>
            {
                minutes = ranges[i];
                if (!live) anchor = focus;
                Refresh(true);
            }, 9);
            Buttons("Charts", new[] { Env.L("Usage", "利用率"), Env.L("Temperature", "温度"), Env.L("Disk I/O", "磁盘读写"), Env.L("Latency", "响应时间"), Env.L("Traffic", "网络流量"), "TCP" }, i =>
            {
                chart = i;
                Draw();
            }, 10);
            events.SelectionChanged += (s, e) =>
            {
                if (binding || events.SelectedItem == null)
                    return;
                Safe(() => Pick((Incident)events.SelectedItem));
            };
            search.TextChanged += (s, e) => Bind();
            plot.SizeChanged += (s, e) =>
            {
                if (right > left)
                    Draw();
            };
            plot.MouseLeftButtonDown += (s, e) => Safe(() =>
            {
                double f = Math.Min(1, Math.Max(0, (e.GetPosition(plot).X - 44) / (plot.ActualWidth - 58)));
                long t = left + (long)((right - left) * f);
                if (t > Env.Now)
                    return;
                var near = Sample.Nearest(samples, t);
                if (near != null && Math.Abs(near.T - t) < Math.Min(Env.GapMs, Math.Max(4500, 3 * (right - left) / plot.ActualWidth)))
                    t = near.T;
                live = false;
                anchor = (left + right) / 2;
                Clear();
                focus = t;
                Display();
                Draw();
            });
            timer.Interval = TimeSpan.FromMilliseconds(Env.IntervalMs);
            timer.Tick += (s, e) =>
            {
                try
                {
                    Refresh(false);
                }
                catch (Exception ex)
                {
                    Text("Status", Env.L("Refresh failed", "刷新失败"));
                    Text("Footer", ex.Message);
                }
            };
            w.Closed += (s, e) => timer.Stop();
        }

        void Clear()
        {
            binding = true;
            events.SelectedItem = null;
            binding = false;
            selected = null;
        }

        void Go()
        {
            DateTime t;
            if (!DateTime.TryParseExact(when.Text.Trim(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t) && !DateTime.TryParse(when.Text, out t))
                throw new FormatException(Env.L("Enter a local time in YYYY-MM-DD HH:mm:ss format.", "请填写日期和时间，格式为 YYYY-MM-DD HH:mm:ss。"));
            if (t > DateTime.Now.AddSeconds(1))
                throw new FormatException(Env.L("Cannot go to a future time.", "不能定位到未来时间。"));
            Keyboard.ClearFocus();
            Navigate(Env.Time(t));
        }

        void Navigate(long t)
        {
            live = false;
            Clear();
            anchor = focus = t;
            Refresh(true);
        }

        void Pick(Incident item)
        {
            prior = item.BeforeRestart(db);
            selected = item;
            live = false;
            anchor = focus = item.T;
            Refresh(true);
            C<ScrollViewer>("Scroll").ScrollToHome();
        }

        void Mark()
        {
            long t = Env.Now;
            string key = Guid.NewGuid().ToString("N");
            db.Event(t, "Marker", Env.L("Manual marker", "手动标记"), Env.L("Review nearby process, hardware and network activity.", "请核对这个时刻前后的进程、硬件和网络变化。"), Env.Product, key);
            filter = "Marker";
            search.Clear();
            lastEventSync = 0;
            Refresh(true);
            var e = all.First(x => x.Key == key);
            events.SelectedItem = e;
            events.ScrollIntoView(e);
        }

        void Bind()
        {
            binding = true;
            string term = search.Text.Trim();
            var view = all.Where(x => (filter == "All" || x.Kind == filter) && (term.Length == 0 || (x.Title + " " + x.Stamp + " " + x.Src + " " + x.Detail).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            events.ItemsSource = view;
            if (selected != null)
                events.SelectedItem = view.FirstOrDefault(e => e.Key == selected.Key);
            Text("Count", view.Count + Env.L(" events", " 条"));
            Highlight("Filters", Array.IndexOf(cats, filter));
            binding = false;
        }

        void Refresh(bool force)
        {
            long now = preview ? previewTime : Env.Now, last;
            long.TryParse(db.One("SELECT max(t) FROM samples"), out last);
            bool running = preview || Running();
            var status = C<TextBlock>("Status");
            status.Text = !running ? Env.L("Stopped", "已停止") : last == 0 ? Env.L("Starting", "正在启动") : now - last > 16000 ? Env.L("Sampling delayed", "采样延迟") : Env.L("●  Recording   ", "●  记录中   ") + Env.Local(last).ToString("HH:mm:ss");
            status.Foreground = B(running && last != 0 && now - last < 16000 ? "#54E1BC" : "#FFC687");
            C<Button>("Start").Visibility = running ? Visibility.Collapsed : Visibility.Visible;
            if (force || now - lastEventSync > 9000)
            {
                string sign = db.One("SELECT count(*)||':'||coalesce(max(rowid),0) FROM events");
                if (sign != signature)
                {
                    all = Incident.Load(db, 0, long.MaxValue);
                    signature = sign;
                    Bind();
                }

                lastEventSync = now;
            }

            if (live)
            {
                focus = last > 0 && now - last < 16000 ? last : now;
                right = now;
                left = right - minutes * 60000L;
            }
            else if (force)
            {
                left = anchor - minutes * 30000L;
                right = anchor + minutes * 30000L;
            }

            if (!force && !live && right < now - 20000)
                return;
            samples = Sample.Load(db, left, right);
            Display();
            Draw();
        }

        void Display()
        {
            if (!when.IsKeyboardFocusWithin)
                when.Text = Env.Local(focus).ToString("yyyy-MM-dd HH:mm:ss");
            C<Button>("Live").Background = B(live ? "#21504F" : "#213249");
            Highlight("Ranges", Array.IndexOf(ranges, minutes));
            C<Border>("Notice").Visibility = selected == null ? Visibility.Collapsed : Visibility.Visible;
            if (selected != null)
            {
                Text("EventTitle", selected.Title + "   ·   " + Env.Local(selected.T).ToString("yyyy-MM-dd HH:mm:ss"));
                var button = C<Button>("Prior");
                button.Visibility = prior > 0 ? Visibility.Visible : Visibility.Collapsed;
                button.ToolTip = prior > 0 ? Env.L("Last sample ", "上次采样 ") + Env.Local(prior).ToString("yyyy-MM-dd HH:mm:ss") + Env.L(", possibly earlier than the failure.", "，可能与故障时间存在间隔。") : "";
                Text("EventDetail", selected.Src + (string.IsNullOrEmpty(selected.Detail) ? "" : "\n" + selected.Detail));
            }

            var p = Sample.Nearest(samples, focus);
            if (p == null || Math.Abs(p.T - focus) > Env.GapMs)
            {
                foreach (string id in new[] { "Cpu", "Gpu", "Ram", "Ping", "TopCpu", "TopMem", "Disks" })
                    Text(id, "—");
                foreach (string id in new[] { "CpuInfo", "GpuInfo", "RamInfo", "NetInfo", "More" })
                    Text(id, "");
                Text("SampleTime", Env.L("No nearby samples. Click a line or choose Live for current data.", "该时刻附近没有采样。点击曲线或选择「实时」返回最新记录。"));
            }
            else
            {
                Text("Cpu", p.F(Metric.Cpu, "%"));
                Text("Gpu", p.F(Metric.Gpu, "%"));
                Text("Ram", p.F(Metric.Ram, "%"));
                Text("Ping", p.Ping);
                Text("CpuInfo", double.IsNaN(p.V[Metric.CpuTemp]) ? Env.L("No CPU sensor", "温度未接入") : p.F(Metric.CpuTemp, " °C") + "  " + p.F(Metric.CpuPower, " W"));
                Text("GpuInfo", p.F(Metric.GpuTemp, " °C") + "   " + p.F(Metric.GpuPower, " W"));
                Text("RamInfo", Env.L("Free ", "可用 ") + p.F(Metric.Available, " GiB"));
                Text("NetInfo", p.Row[Metric.Nic] + " · TCP " + p.F(Metric.Connections));
                Text("TopCpu", string.IsNullOrWhiteSpace(p.Row[Metric.TopCpu]) ? "—" : p.Row[Metric.TopCpu]);
                Text("TopMem", p.Row[Metric.TopMemory]);
                Text("Disks", p.Row[Metric.Disks]);
                Text("More",
                    Env.L("Free space   System ", "可用空间   系统盘 ") + p.F(Metric.SystemFree, " GiB") +
                    Env.L("    Data ", "    数据盘 ") + p.F(Metric.DataFree, " GiB") +
                    Env.L("     ·     VRAM ", "     ·     显存 ") + p.F(Metric.Vram, " MiB", "0") +
                    Env.L("     ·     Commit ", "     ·     提交率 ") + p.F(Metric.Commit, "%") +
                    Env.L("\nReceiving ", "\n接收 ") + p.F(Metric.Receive, " MiB/s", "0.000") +
                    Env.L("    Sending ", "    发送 ") + p.F(Metric.Send, " MiB/s", "0.000") +
                    Env.L("    Retransmits ", "    重传 ") + p.F(Metric.Retransmits, Env.L(" segments/s", " 段/秒")) +
                    "    DPC " + p.F(Metric.Dpc, "%", "0.00"));
                Text("SampleTime", Env.L("Sample ", "采样 ") + Env.Local(p.T).ToString("yyyy-MM-dd HH:mm:ss") + "   ·   " + samples.Count +
                    Env.L(" samples   ·   Click a line to inspect. Gaps indicate missing data.", " 个采样点   ·   点击图表回看，空白处表示无有效读数"));
            }

            Text("Footer", (preview ? "DEMO-PC" : Environment.MachineName) + "    /    " + (live ? Env.L("Live", "实时") : Env.L("Review", "回看")) + "    " +
                Env.Local(left).ToString("MM-dd HH:mm:ss") + "  –  " + Env.Local(right).ToString("MM-dd HH:mm:ss") +
                Env.L("    ·    The recorder can keep running in the tray", "    ·    关闭窗口后，托盘记录器可继续运行"));
        }

        void CreateWindow()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Dashboard.xaml"))
                w = (Window)XamlReader.Load(stream);
            Labels.Apply(w);
            w.Width = Math.Min(w.Width, SystemParameters.WorkArea.Width - 12);
            w.Height = Math.Min(w.Height, SystemParameters.WorkArea.Height - 12);
        }

        void Run()
        {
            CreateWindow();
            using (db = new Store(true))
            {
                Start();
                Setup();
                Refresh(true);
                timer.Start();
                w.ShowDialog();
            }
        }

        [STAThread]
        static void Main()
        {
            try
            {
                new Dashboard().Run();
            }
            catch (Exception e)
            {
                Env.Log(e.ToString());
                Environment.ExitCode = 1;
                MessageBox.Show(e.Message, Env.Product);
            }
        }
    }
}
