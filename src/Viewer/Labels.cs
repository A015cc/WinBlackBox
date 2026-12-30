using System.Windows;

namespace WinBlackBox
{
    static class Labels
    {
        public static void Apply(Window window)
        {
            window.Resources["Label.Startup"] = Env.L("Start at sign-in", "登录自启");
            window.Resources["Label.StartupTip"] = Env.L("Start the tray recorder when you sign in to Windows", "仅在当前 Windows 用户登录后启动托盘记录器");
            window.Resources["Label.Start"] = Env.L("Record", "开始记录");
            window.Resources["Label.Folder"] = Env.L("Folder", "文件夹");
            window.Resources["Label.Export"] = Env.L("Export", "导出报告");
            window.Resources["Label.ExportTip"] = Env.L("Export a text summary and sample CSV for the displayed range", "导出图表所选时间范围的复盘报告和采样明细");
            window.Resources["Label.Mark"] = Env.L("＋  Mark now", "＋  标记此刻");
            window.Resources["Label.Timeline"] = Env.L("Event timeline", "事件时间线");
            window.Resources["Label.SearchTip"] = Env.L("Filter by title, date, process, event ID or source", "搜索标题、日期、进程名、事件 ID 或来源，清空可还原全部事件");
            window.Resources["Label.Search"] = Env.L("Search events, processes or dates", "搜索进程、日期或事件编号");
            window.Resources["Label.Live"] = Env.L("Live", "实时");
            window.Resources["Label.Back"] = Env.L("Back half a window", "向前移动半个窗口");
            window.Resources["Label.TimeTip"] = Env.L("Enter a local date and time (YYYY-MM-DD HH:mm:ss), then press Enter", "输入本地日期和时间，例如 YYYY-MM-DD HH:mm:ss，按回车定位");
            window.Resources["Label.Go"] = Env.L("Go", "定位");
            window.Resources["Label.Forward"] = Env.L("Forward half a window", "向后移动半个窗口");
            window.Resources["Label.Prior"] = Env.L("Before restart", "查看重启前记录");
            window.Resources["Label.CpuTip"] = Env.L("CPU temperature and package power need HWiNFO shared memory", "CPU 温度与封装功耗需要 HWiNFO 传感器共享内存");
            window.Resources["Label.Cpu"] = Env.L("CPU usage", "CPU  ·  占用");
            window.Resources["Label.Gpu"] = Env.L("GPU usage", "GPU  ·  占用");
            window.Resources["Label.Ram"] = Env.L("Memory", "内存  ·  占用");
            window.Resources["Label.Ping"] = Env.L("Gateway RTT", "本地网关  ·  延迟");
            window.Resources["Label.PingTip"] = Env.L("ICMP round trip to the local IPv4 gateway", "网关延迟为 ICMP 往返时间。0 ms 表示小于 1 毫秒。");
            window.Resources["Label.TopCpu"] = Env.L("Top processes by CPU", "CPU 占用较高的进程");
            window.Resources["Label.TopMem"] = Env.L("Largest working sets", "内存工作集较大的进程");
            window.Resources["Label.More"] = Env.L("Storage and network", "磁盘与网络");
            window.Resources["Label.Retention"] = Env.L("5 s interval   ·   14 days of samples   /   30 days of events", "采样 5 秒   ·   保留 14 天   /   事件 30 天");
        }
    }
}
