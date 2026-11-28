<div align="center">
  <img src="docs/logo.png" alt="AuraClean" width="800">
  <br>

  <p>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-blue?style=flat-square&logo=windows" alt="Platform" />
    <img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet" alt=".NET 10" />
    <img src="https://img.shields.io/badge/Version-1.6.0--rc.2-5C6600?style=flat-square" alt="v1.6.0-rc.2" />
    <img src="https://img.shields.io/badge/License-MIT-2ea44f?style=flat-square" alt="MIT License" />
  </p>

  <p>Clean junk · Boost RAM · Scan threats · Manage startups · Shred files · Analyze storage<br/>Built with .NET 10 &amp; WPF — wrapped in a sleek dark UI</p>


</div>

## Screenshots

<div align="center">
  <img src="docs/screenshot-dashboard.png" alt="Dashboard — System Health" width="%">
  <img src="docs/screenshot-uninstaller.png" alt="Surgical Uninstaller" width="%">
  <img src="docs/screenshot-systeminfo.png" alt="System Info" width="%">
</div>

## Features

**Cleanup**
- **Uninstaller** — Deep uninstall with review-first leftover scanning and force-remove support for broken MSI entries. Leftover files and folders are matched against the program's own install evidence (never name-guessed alone) and moved — never permanently deleted — into a recoverable backup
- **Leftover Backups** — Restore anything the Uninstaller's deep scan removed, see how much backup disk space is in use, and recover automatically from a crash or unexpected shutdown mid-removal or mid-restore
- **System Cleaner** — Scans 15 junk categories: temp files, Windows Update cache, prefetch, crash dumps, Recycle Bin, WinSxS, and more
- **RAM Booster** — Trim working sets and purge the standby list using native Windows APIs
- **Privacy Clean** — Clear browser caches; in Advanced mode also site/tracking data (signs you out of websites), SQLite VACUUM, and DNS flush

**Analyze**
- **Storage Map** — Visual treemap disk analyzer with breadcrumb navigation and top-10 largest files
- **Install Monitor** — Before/after snapshot diffing to see exactly what an installer changed
- **Startup Manager** — View, enable, disable, or remove startup entries from Registry, shell:startup, and Task Scheduler
- **Duplicate Finder** — 3-pass detection: file size → partial hash → full SHA-256
- **Large File Finder** — Find files above a configurable threshold (50 MB – 1 GB), batch delete

**Tools**
- **File Shredder** — Secure multi-pass deletion (Quick Zero, Random, DoD 5220.22-M, Enhanced 7-pass)
- **System Info** — Hardware inventory with weighted performance scoring and letter grades (S–F)
- **Quarantine** — Isolate suspicious files with restore capability and auto-expiry
- **Software Updater** — Check installed programs for available updates
- **Disk Optimizer** — TRIM, defrag, and optimization recommendations for HDD/SSD
- **File Recovery** — Scan and recover recently deleted files
- **Empty Folder Finder** — Detect empty folders from low-risk temp/cache roots; results require explicit selection before removal
- **App Installer** — Bundle installer for streamlined application deployment; installers must be Authenticode-signed (unsigned ones require explicit approval)

**Security**
- **Threat Scanner** — Heuristic malware/adware/PUP detection with real-time file, process, startup, service, and hosts-file scanning

---

## Getting Started

### Install (release candidate)

Download the MSI installer from the release page (artifacts are named `AuraClean-<version>-win-x64.msi`), verify it against `SHA256SUMS.txt`, and run it:

```powershell
msiexec /i AuraClean-1.6.0-rc.2-win-x64.msi          # interactive; add /qn for a silent install
```

- Installs to `%ProgramFiles%\AuraClean` (protected), adds a Start Menu shortcut (optional desktop shortcut) and registers AuraClean in **Installed apps**.
- Your settings, logs, backups and recovery data stay in `%LocalAppData%\AuraClean` and are **never** removed by install, upgrade or uninstall.
- A single self-contained **portable EXE** (`...-portable.exe`) is also published for trying AuraClean without installing.
- Release candidates are **not yet code-signed**: expect an "Unknown publisher" UAC prompt and a SmartScreen warning.

Full details (upgrade, uninstall, migrating from `install.ps1`, checksums, signing status): [docs/INSTALL.md](docs/INSTALL.md). Maintainers: [docs/RELEASE.md](docs/RELEASE.md).

> AuraClean requires **Administrator privileges** for system-level operations.

> `install.ps1` is now a **developer-only** script (builds from source into `%LocalAppData%\AuraClean`). Use the MSI for normal installation.

### Build from Source

```powershell
# Requires: .NET 10.0 SDK, Windows 10/11 x64

git clone https://github.com/ant3869/AuraClean.git
cd AuraClean

# Using the build helper
.\build.ps1              # Debug build
.\build.ps1 -Release     # Release publish (single-file ~73 MB)
.\build.ps1 -Run         # Build + launch
.\build.ps1 -Clean       # Clean artifacts

# Or standard dotnet commands
dotnet build -c Debug AuraClean/AuraClean.csproj
```

### Publish Portable EXE

```powershell
dotnet publish -c Release AuraClean/AuraClean.csproj
```

Produces a **self-contained single-file executable** (~73 MB). No .NET runtime required on the target machine.

---

## Tech Stack

| | Technology | Purpose |
|---|---|---|
| ⚙️ | [.NET 10.0](https://dotnet.microsoft.com/) | Runtime & SDK |
| 🖼️ | [WPF](https://github.com/dotnet/wpf) | UI framework |
| 🎨 | [MaterialDesign XAML Toolkit](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit) | UI components & theming |
| 🏗️ | [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MVVM source generators |
| 💾 | [System.Data.SQLite](https://www.nuget.org/packages/System.Data.SQLite.Core) | Browser database cleanup |
| 📋 | [TaskScheduler](https://www.nuget.org/packages/TaskScheduler) | Startup & scheduled task management |

---

## How It Works

AuraClean follows the **MVVM** pattern with static async services. Every long-running operation supports progress reporting and cancellation.

Native Windows APIs (P/Invoke) are used where needed:
- `EmptyWorkingSet` / `NtSetSystemInformation` for memory optimization
- `MoveFileEx` for boot-time deletion of locked files
- Restart Manager API for detecting which processes hold file locks
- `GlobalMemoryStatusEx` for accurate memory stats

All user data is stored locally in `%LocalAppData%\AuraClean\` — settings, cleanup history, quarantine, snapshots, and logs.

---

## Security

- Hard safety rails on every delete: drive roots, the Windows folder, Program Files, user-profile roots, and known folders (Documents, Desktop, Downloads, …) can never be deleted, and deletion never follows junctions or symbolic links
- Temp files younger than 24 hours and logs younger than 7 days are kept, so running installers and in-progress diagnostics are not broken
- Only the current user's Recycle Bin is emptied; scheduled cleanups are limited to low-risk categories
- Registry keys are deleted only after a successful `.reg` backup, and shared system keys (e.g. `…\Run`) are never deleted
- Threat remediation is surgical: a hijacked hosts entry removes only that line, startup threats remove only their autorun value, Windows components are never quarantined, and heuristic findings are opt-in
- Restore points can be created before cleaning operations
- Dry-run mode and confirmation prompts apply across destructive cleanup tools
- Cleaner preserves common photo/screenshot formats even when they appear inside selected junk folders
- Abandoned application-data cleanup is opt-in and reviewed separately from routine system junk
- Uninstaller leftovers, orphaned registry keys, and empty-folder results are review-first instead of preselected
- Leftover removal never deletes: each item is moved into a crash-safe, write-ahead-journaled backup and can be restored from the Leftover Backups page; an interrupted removal is recovered automatically at the next startup
- DoD 5220.22-M compliant file shredding
- Quarantine with restore and auto-purge
- WinSxS cleanup uses official DISM commands only
- Requires Administrator privileges by design

---

## License

This project is provided as-is for educational and personal use.
