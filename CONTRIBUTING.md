# Contributing

For a bug, start with a short reproduction, Windows version, program version and expected behavior. Please remove identifying details. A synthetic example is ideal. For a vulnerability, see [SECURITY.md](SECURITY.md).

## Local development

1. Work on Windows x64 with .NET Framework 4.8. Use `build.ps1` for the built-in compiler or Visual Studio with the 4.8 targeting pack for the solution. Both projects must be built into the same directory. The shared source targets C# 5.
2. Run `.\test.ps1` in an interactive Windows desktop session. Each language gets a new fixture directory under `artifacts\tests`. Tests render an off-screen WPF window, simulate an interrupted writer, check SQLite recovery, validate event and sensor edge cases, and exercise 24-hour playback.
3. If the viewer changes, run `.\test.ps1 -Screenshots` and review both PNGs. Only use the synthetic test fixtures for published images. Never use a screenshot of personal records.
4. Check `git diff --check` and inspect the list of staged files before opening a pull request. Include how you exercised the change and any missing hardware coverage.

## Where changes belong

| Directory | Responsibility |
| --- | --- |
| `src/Core` | Paths, locale selection, SQLite binding and schema, shared data models |
| `src/Recorder` | Tray lifecycle, counters, optional sensors, event import and alerts |
| `src/Viewer` | WPF timeline, charts, event search, startup opt-in and report export |
| `tests` | Isolated data fixtures and UI tests |

When adding a measurement, update the schema version and migration path, metric ordinals, CSV header, presentation and missing-value tests together. Use stable category IDs for event logic. Keep user-facing strings in English and Simplified Chinese.

## Release checks

Run `.\package.ps1` from a clean checkout. Verify the ZIP in `artifacts\dist` contains exactly two executables, the license and the quick start. Check the sidecar digest with `Get-FileHash -Algorithm SHA256`. The script does not publish anything.

For a manual smoke check, extract into a new writable folder, add an empty `portable.flag`, open the viewer, wait for two samples, mark an event, export, and stop the recorder from the tray. Start it again to check persistence. Use a separate session when another copy is running. Do not force a real crash.

## 中文贡献说明

请附最小复现步骤、Windows 和程序版本、预期与实际表现。不要上传真实数据库、转储文件或未脱敏的截图。优先使用模拟数据。

提交前在 Windows 桌面会话中运行 `.\test.ps1`。界面有变化时，运行 `.\test.ps1 -Screenshots` 并核对中英文截图。修改指标时请同时核对数据库迁移、字段顺序、导出表头和缺失值处理。
