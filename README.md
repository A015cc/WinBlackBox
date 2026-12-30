# WinBlackBox

[简体中文](README.zh-CN.md) · [Download for Windows](https://github.com/A015cc/WinBlackBox/releases/latest) · [How the recorder works](docs/recording.md) · [Contributing](CONTRIBUTING.md)

**What happened just before the PC froze?** WinBlackBox keeps a rolling history of Windows performance and selected system events. Mark a slowdown from the tray, then compare the surrounding CPU, memory, disk and network samples with application hangs, driver errors and restarts.

![WinBlackBox timeline with two bursts of simulated CPU and GPU load and a marker near a disk-latency event](docs/images/dashboard-en.png)

*The screenshot uses a synthetic workload. The viewer and the chart are the real application.*

## Get started

1. Download the `win-x64.zip` asset from [Releases](https://github.com/A015cc/WinBlackBox/releases). Extract both executables into the same local folder.
2. Open **WinBlackBox.exe**. The recorder starts in the notification area. The first interval-based readings appear after about five seconds.
3. After a stall, right-click the tray icon and choose **Mark now**. Double-click the icon to open the viewer and select the marker. Click a point on any chart to inspect that sample.
4. Choose **Export** to save a text summary and CSV for the displayed interval. Check for identifying details before sharing either file.

Closing the viewer leaves the recorder running. Use **Stop recording and exit** in the tray menu to end the session. **Start at sign-in** is opt-in. After a restart, launch the viewer again if you left that setting off.

WinBlackBox targets 64-bit Windows 10 or 11 with .NET Framework 4.8 and Windows SQLite. Tested on Windows 11 x64. The binaries are unsigned. No administrator privileges, installer, account or separate database server are required.

## What you can review

| Signal | What is recorded |
| --- | --- |
| CPU and memory | System busy time, DPC time, physical memory, commit, available memory and top processes by CPU and working set |
| Graphics and temperature | Utilization, VRAM, temperature and power for the first NVIDIA GPU via NVML. Optional CPU package temperature and power via HWiNFO shared memory |
| Storage | Per-disk throughput, busy time and mean latency, plus free space on the system and data volumes |
| Network | Traffic on the selected adapter, local IPv4 gateway latency, established TCPv4 connections and retransmissions |
| Timeline | Manual markers, sustained-load events and selected Windows application, shutdown, storage, network and hardware events |

The chart spans 10 minutes, 1 hour, 6 hours or 24 hours. For a restart, inspect **System** and **Power**. If a usable boundary and an earlier sample exist, choose **Before restart**. A bug-check report can be written *after* the machine comes back. Sampling gaps stay blank.

Five-second sampling can miss short spikes. A gateway timeout alone cannot establish an Internet outage. Missing sensors appear as dashes. Read the [interpretation and troubleshooting guide](docs/recording.md) for limits and thresholds.

## Privacy and storage

- Samples stay on the PC for about **14 days**. Events and markers stay for about **30 days**, capped at 20,000 entries during cleanup. Manual exports remain until you remove them.
- **Folder** opens `%LOCALAPPDATA%\WinBlackBox` by default. To store everything alongside the executables, create an empty `portable.flag` there before launching either program. Choose a private, writable folder.
- The recorder sends one ICMP echo request to the selected IPv4 gateway per sample when a gateway is available. There is no telemetry upload, cloud sync or listening server.
- SQLite data and exports are unencrypted. They may include machine, application, process, module and adapter names. Do not attach the database, crash dumps or raw reports to public issues.

The UI follows the Windows display language, with English and Simplified Chinese available. Set `WINBLACKBOX_LANG` to `en` or `zh` before starting both executables to override it. Existing event text keeps the language used when the event was recorded.

## Build from source

Use PowerShell 5.1 or newer on Windows x64 from the repository root. The scripts use the .NET Framework compiler without a NuGet restore.

```powershell
.\build.ps1
.\test.ps1
.\package.ps1
```

The first command builds both programs under `artifacts\bin`. Tests use isolated fixtures in `artifacts\tests`. Packaging runs the tests, then writes an allowlisted ZIP and a SHA-256 checksum to `artifacts\dist`. For Visual Studio, open [WinBlackBox.sln](WinBlackBox.sln) with the .NET Framework 4.8 targeting pack installed.

## License

[MIT](LICENSE). Windows, NVIDIA and HWiNFO components are supplied by their respective vendors and are not distributed in this project.
