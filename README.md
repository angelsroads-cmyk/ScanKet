# ScanKet – see what eats your disk

**English** · [Русский](README.ru.md)

**ScanKet** is a free, small (≈ 700 KB) disk toolkit for Windows XP – 11 with a neon synthwave look.
A sunburst chart shows where your space went. Next to it: drive health (S.M.A.R.T.), a disk speed test, safe cleanup and HDD defragmentation, all in one portable exe.

![ScanKet main window](docs/screenshots/main-dark.png)

## Download

➡ **[Latest release](../../releases/latest)**

| File | What it is |
|---|---|
| **`ScanKet_Portable_<version>.zip`** | **Recommended.** Unzip anywhere and run, nothing is installed. |
| `ScanKet_Setup_<version>.exe` | Installer with Start menu and desktop shortcuts. No third-party offers. |
| `ScanKet_Setup_<version>-Yandex.exe` | The same installer, plus an optional Yandex Browser offer (Windows 10/11, off by default – installed only if you tick it). Some antivirus programs flag installers with such offers as adware. |

Check the files against `SHA256SUMS.txt`.

No admin rights needed to install or run. Settings stay next to the exe in portable mode.

## What it does

| | |
|---|---|
| 🌀 **Disk space map** | Interactive sunburst chart. Click a ring to go deeper, scroll to change the depth, and double-click to open a file. Folders and files are drawn differently. Small files are grouped. |
| ⚡ **Fast scan** | Hundreds of thousands of files in seconds, with long-path support. Junctions are never followed, so the scan cannot loop. A ring around the center shows how much of the used space is already scanned and the time left; a stopped or incomplete scan is marked on the chart. A click on a drive only selects it – the scan starts with the "Scan" button or a double click, and "Stop (Esc)" ends it. After every scan the status bar shows files/s and the real read speed of the drive. |
| 🪟 **Windows shortcuts** | This PC, Disk Cleanup, Programs and Features and the Recycle Bin, one click away in the header. |
| 🔎 **Search (Ctrl+F)** | Words in the name (`*` and `?` work), size (`>100MB`, `<1KB`), extension (`*.mp4`) and kind (`type:video`). Everything else on the chart is dimmed and the matches glow. F3 opens the list of results. |
| 🛠 **Standard and Advanced modes** | Standard mode keeps only what an ordinary user needs. Advanced mode (switch in the header) adds tools for administrators and DevOps: size on disk (honest for sparse, compressed and cloud-only OneDrive files), JSON export, owner and permissions, a console in any folder, several folders in one chart, Computer Management, Disk Management, Services and Event Viewer, and the cloud cost of old files. |
| 🤖 **Automation** | `ScanKet.exe /report:D:\ /out:report.json` scans without a window and writes a JSON (or `.csv`) report for scripts, schedulers and monitoring. Exit code 0 means OK, 1 means some folders could not be read. |
| 🖧 **Servers and shares** (advanced) | The "+" menu next to "Choose folder" can scan the folders from a list file (`\\server\share`, one per line, also `/report:@list.txt`) and compare two JSON reports, for example two servers or two dates. It also lists the fastest growing folders over 7, 30, 90 or 365 days (`/growth /days:30 /out:growth.json`) and can create a daily snapshot task in the Windows Task Scheduler (`/snapshot:D:\`). |
| 🩺 **Drive health (S.M.A.R.T.)** | Good / Caution / Bad verdict, temperature, SSD wear, power-on hours, total writes and the full attribute table. NVMe and SATA are supported. |
| 🏎 **Drive performance** | Sequential and random read/write tests (SEQ1M Q8T1, SEQ1M Q1T1, RND4K Q32T1, RND4K Q1T1, plus NVMe, peak and real-world profiles) in MB/s, GB/s, IOPS and µs. The tests use direct uncached I/O with a real queue depth. The window also shows how the drive is connected (SATA I/II/III, or PCIe generation and lanes for NVMe) with the limit of that link, warns when the link runs slower than the drive supports, and compares the result with the typical speed of this class of drive. |
| 🧹 **Safe cleanup** | Temp files, crash dumps, error reports, shader caches and browser caches (never passwords, cookies or history), Recycle Bin, and stale registry entries. The registry is backed up to `.reg` before any change. Deletions cannot be redirected through junctions. |
| 🧩 **Drive optimization** | Detects HDD vs SSD for real. HDD: cluster map and defragmentation of the whole drive or a single file or folder, done by Windows' own `FSCTL_MOVE_FILE`. SSD: defragmentation is blocked. Instead you get TRIM status, a "run TRIM now" button and a few safe Windows tweaks with an "as it was" button. |
| 🗂 **File tools** | Open, copy, move, rename, recycle, SHA-256 and CSV report, from the chart or the list. |
| 👯 **Duplicate finder** | Exact comparison: size, then content hash, then byte by byte before anything is removed. Reference folders are never touched. Rules decide which copy stays (newest, oldest, shortest path, folder order). Filter by type and size, sort, and include or exclude whole groups. At least one copy of every group always stays. Duplicates go to the Recycle Bin (default), to a quarantine folder, or are deleted permanently after an extra confirmation. Every operation has a journal and can be undone. |
| 📦 **Old files** | Finds files nobody opened or changed for 1, 2, 3, 4 or 5+ years and shows how much space each age takes. "Copy to archive" makes a backup, "Move to archive" frees the space: files go to `ScanKet Archive <date>` on another drive with the original folder structure. Every copy is checked byte by byte before the original is deleted, and free space is checked first. Every operation has a journal and can be undone. Windows, Program Files, AppData, hidden and system files are skipped by default. |
| Δ **What changed** | After every complete scan ScanKet keeps a small snapshot of the folder sizes (and of files of 10 MB and more) on your computer. Next time the status bar tells how much the drive grew since then, and the Δ window shows which folders grew or shrank, by how much, and what is new or gone. There are two views: by folders, or "where exactly" for the folders and big files that changed by themselves. You can compare with any of the last 20 snapshots. |
| 📈 **History** | Drive health, performance, cleanup and optimization keep a history. Drive health also shows what changed since the last check, for example growing media errors or bad sectors. |
| 🛡 **Careful deletion** | Before anything is deleted, a window shows exactly what goes away: path, size, files, folders and the largest contents. "Cancel" is the default button, and big deletions need an extra tick. Del works only on the item you selected. Every deletion is written to a journal together with the file list. |
| 🌍 **8 languages** | English, Русский, 中文, Español, Italiano, Français, Deutsch, 한국어. |
| 🌗 **Dark & light themes** | Neon night or a soft pastel day. |
| 🖥 **Runs everywhere** | Windows XP SP3, Vista, 7, 8, 10 and 11, x86 and x64. It needs .NET Framework 4.0, which is built into Windows 8 – 11. |

<p>
<img src="docs/screenshots/duplicates.png" width="49%" alt="Duplicate finder">
<img src="docs/screenshots/performance.png" width="49%" alt="Drive performance test">
</p>
<p>
<img src="docs/screenshots/optimize-ssd.png" width="49%" alt="SSD optimization">
<img src="docs/screenshots/main-light.png" width="49%" alt="Light theme">
</p>
<p>
<img src="docs/screenshots/about.png" width="49%" alt="About">
</p>

## Privacy

ScanKet collects nothing and sends nothing. There is no telemetry and no account.
The program touches the internet only when you click a link. The regular installer can also download a third-party browser, but only if you leave its checkbox on. The portable zip and the main installer never do.

## Command line

```
ScanKet.exe D:\            scan a folder or drive
ScanKet.exe /health:C:     drive health
ScanKet.exe /perf:D:       speed test
ScanKet.exe /dupes:D:\     duplicate finder
ScanKet.exe /old:D:\       old files and archive
ScanKet.exe /diff:D:\      what changed since earlier scans
ScanKet.exe /report:D:\ /out:report.json [/top:50] [/depth:3]   headless report (JSON or .csv)
ScanKet.exe /report:@servers.txt /out:report.json              folders from a list file
ScanKet.exe /snapshot:D:\        keep a snapshot without a window (for the Task Scheduler)
ScanKet.exe /growth /days:30 /out:growth.json                  fastest growing folders
ScanKet.exe /optimize:D:   optimization / defragmentation
ScanKet.exe /clean         cleanup
ScanKet_Setup_<version>.exe /silent [/portable] [/dir "path"] [/lang:en]
```

## Build from source

You only need the `csc.exe` that ships with Windows (.NET Framework 4.x). No Visual Studio and no NuGet.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The results go to `dist\`.

## Support the project

ScanKet is free, with no ads and no subscriptions. If it helped you, a star ⭐ on GitHub helps other people find it.
Donations are welcome too:

- **Bitcoin:** `1CJxmubVycbZM7AofLgFz6E7oCiKajqhg5`
- **Spasibo Mir (Russia):** https://spasibomir.ru/pay/35492

## License

© 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
ScanKet is **freeware**: you may use it for free, privately or commercially, and share the unmodified distribution. The source code is published for transparency and review. It is not an open-source license. See [LICENSE.txt](LICENSE.txt) for the full terms.
