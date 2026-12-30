# Understanding a recording

[English overview](../README.md) · [中文说明](../README.zh-CN.md) · [中文排查指南](#故障排查)

## Review a specific incident

1. Choose the marker, application hang or system event nearest to the problem. A 10-minute review shows five minutes on either side. The right side may still be filling in.
2. Select **Usage** and click just before the event. Check the process lists, memory commit and CPU. Switch to **Disk I/O**, **Latency**, **Traffic**, **Temperature** or **TCP** without changing the selected time.
3. Compare several samples. If disk latency is high, inspect individual drives below the chart. The highest mean latency and the busiest disk can belong to different devices.
4. If Windows restarted, check **Power** and **System**. Event 41 describes an unclean shutdown detected at startup. Its time is not necessarily the failure time. Event 6008 can include a prior shutdown estimate. WinBlackBox preserves the original write time in the details. If the report cannot be associated with a boot boundary, **Before restart** stays hidden.
5. Select **Export**. Each export creates a new folder in `reports` with a localized `summary.txt` and a UTF-8 `samples.csv`. P95 uses the nearest-rank percentile over valid observations in the selected range. Network timeouts are counted separately.

### Interpreting fields

- **CPU** uses differences between system time counters. The first CPU reading needs two samples. A process's CPU percentage is relative to all logical processors. Short-lived or inaccessible processes may be absent. Identical names can refer to separate processes.
- **Memory** is physical use. Commit is the fraction of the system commit limit in use. Working sets include shared pages and should not be summed as physical memory.
- **Storage** uses Windows PhysicalDisk counters. Rates are MiB/s. Disk latency is mean milliseconds per transfer over the interval. Free space is reported for the Windows and database volumes, which may be the same.
- **Gateway** is a single ICMP echo with a 550 ms timeout. The first active Ethernet interface with an IPv4 gateway is preferred, then Wi-Fi. VPNs and multiple routes can change which adapter is observed. CSV values of `-1` mean no reply or ping failure and `-2` means no eligible gateway. These figures do not measure a specific game server or ISP.
- **TCP** shows machine-wide established IPv4 connections and retransmitted segments per second. The two series share a scale and have different units.
- **Sensors** are optional. The recorder looks for NVML from the installed NVIDIA driver and the HWiNFO shared memory block. It accepts fresh CPU Package and CPU Package Power labels, ignoring stale or malformed data. Other GPU vendors are not covered in this release. A missing reading is not zero.

### When an event is added

One event is written after three consecutive matching samples. Values below the threshold or missing readings reset that rule. A sampling gap over 15 seconds resets all streaks.

| Rule | Trigger |
| --- | --- |
| CPU or DPC | CPU ≥ 95% or DPC ≥ 10%, tracked separately |
| Memory | Physical memory ≥ 92% or commit ≥ 95% |
| Storage | At least one disk with mean latency ≥ 50 ms |
| Network | Missing gateway or no ICMP reply, or a separate rule for RTT ≥ 80 ms |
| Temperature | GPU ≥ 85 °C or CPU package ≥ 95 °C, tracked separately |

The thresholds draw attention to sustained conditions. They do not establish hardware failure or a cause.

### Storage and troubleshooting

The tray recorder and viewer share a Windows SQLite database in WAL mode. Samples are committed individually. Selected Windows System and Application events are imported on launch and about once a minute, with overlap and de-duplication. A scan considers up to 50,000 recent candidates per log. Cleanup runs at startup and about hourly.

- **Missing data after restarting** — Check whether the tray recorder started. Before-sign-in monitoring is outside the scope of the app. Check for a change in portable mode.
- **Blank counters** — Check whether Windows Performance Monitor can read the same counters. Optional sensors can remain unavailable while other readings continue.
- **Recording delayed** — Verify the folder is writable and the volume is attached. See `data/recorder.log` if present. A busy PC or sleep can also interrupt sampling.
- **Remove the app** — Disable Start at sign-in in the original folder. Close the viewer and exit the tray. Back up the entire data directory before removing it. Avoid moving a live SQLite database separately from its WAL. Removing the binaries does not remove default per-user records or exports.

## 故障排查

### 回看卡顿

1. 在左栏选中最近的标记或无响应事件。10 分钟窗口以事件为中心，右侧尚未发生的部分会留空。
2. 点击曲线上的时间点，依次切换利用率、温度、磁盘读写、响应时间、网络流量与 TCP。下方进程榜、分盘数据会随时间点更新。
3. 高延迟和最高忙碌比例可能来自不同磁盘，请对照分盘明细。进程榜允许同名进程。内存工作集包含共享页，不能直接相加。
4. 若发生意外重启，查看「系统」和「启停」。事件 41 通常在恢复启动后写入。事件 6008 有时包含较早的关机估计时间，原始写入时间会保留在详情里。只有能找到可靠的时间边界和更早采样时才显示跳转按钮。
5. 点击「导出报告」生成文字摘要和 CSV。P95 仅使用有效采样。网关超时和无可用网关单独计数。

### 读数和提醒

首次采样需要建立 CPU 等计数器的基线。采样间隔超过 15 秒时会断开曲线并清除连续计数。连续三次命中才产生一条提醒，恢复后重新计数。

| 项目 | 触发条件 |
| --- | --- |
| CPU 和 DPC | CPU ≥ 95% 或 DPC ≥ 10%，两条规则单独计数 |
| 内存 | 物理内存使用率 ≥ 92% 或提交率 ≥ 95% |
| 磁盘 | 任一磁盘平均响应 ≥ 50 ms |
| 网络 | 无网关或探测未响应，另有网关延迟 ≥ 80 ms 的独立规则 |
| 温度 | GPU ≥ 85 °C 或 CPU 封装 ≥ 95 °C，各自计数 |

程序优先选择有 IPv4 网关的活动以太网接口，然后才是无线网络。网关探测超时为 550 ms。CSV 里 `-1` 表示探测失败，`-2` 表示没有适用的网关。TCPv4 统计覆盖整台电脑。网关探测无法反映具体游戏服务器的延迟。

### 找不到记录时

- 检查托盘图标和登录自启设置。程序不在用户登录前运行。
- 检查程序目录是否新增或移除了 `portable.flag`。两种存储方式各有独立数据目录，不会自动搬迁历史。
- 记录延迟时检查磁盘空间和目录权限。如有 `data/recorder.log`，可在本地查看。
- 日志在启动时回查，之后约每分钟同步一次，每个日志每次最多检查最近 5 万条候选事件。清理在启动时和运行期间约每小时进行一次。
- 卸载前先在原目录取消登录自启，再关闭界面和托盘。需要保留历史时先完整备份数据目录。数据库仍在使用时，不要单独移动主文件和 WAL。
