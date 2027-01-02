<p align="center">
  <img src="docs/images/logo.png" width="108" alt="Nabız pulse icon" />
</p>

<h1 align="center">Nabız</h1>
<p align="center">
  Find out what slowed down your PC and where your disk space went.<br />
  Compare folders over time, spot busy apps and review files before cleaning up. Free for Windows x64.
</p>
<p align="center">
  <a href="https://github.com/fatihcvs/Nabiz/releases/latest/download/Nabiz-Setup.exe"><img src="https://img.shields.io/badge/Download_Setup-Windows_x64-55e4be?style=for-the-badge" alt="Download Nabız Setup for 64-bit Windows" /></a>
</p>
<p align="center">
  <a href="https://github.com/fatihcvs/Nabiz/releases/latest">Release notes and checksums</a> · <a href="#quick-start">Quick start</a> · <a href="#detailed-guide">Detailed guide</a> · <a href="#updates">Updates</a> · <a href="#build-and-test">Build and test</a>
</p>

<p align="center"><img src="docs/images/overview.png" width="870" alt="Nabız showing processor, memory, graphics and storage charts with sample readings" /></p>

**New in 1.7** · Open **Drivers** or **Software**, check for updates and choose **Update all** to review the queue. You can also update a single item.

## Quick start

1. [Download Nabiz-Setup.exe](https://github.com/fatihcvs/Nabiz/releases/latest/download/Nabiz-Setup.exe) and run it. One installer includes the app and all five languages.
2. Open **Nabız** from Start. Choose the globe at the bottom left to switch between English, Türkçe, Deutsch, Español and Français. English is the default.
3. When your PC slows down, select **Why is it slow?** to review the last minute. Select a resource to see its chart.
4. If your PC freezes briefly, choose **Mark stutter** as soon as it responds. Open **Event log** to review the preceding 30 seconds.
5. Open **Maintenance** to review your PC. Nothing is deleted by the check.
6. If a drive is almost full, open **Disk map** and choose a folder or drive. Select a large rectangle to look inside.
7. Select **Changes → Save baseline**. After a few days, scan the same location and return to **Changes** to see what grew.

> [!IMPORTANT]
> The Windows installer has no Authenticode publisher certificate. Windows may show an unknown-publisher warning. Get the installer from this repository and check the SHA-256 value on the release page before running it.

<details>
<summary><b>Installation, requirements and file verification</b></summary>

Use a 64-bit Windows PC with .NET Framework 4.8. The installer targets Windows 10 build 19041 or later. Local release testing was performed on Windows 11 x64. Setup installs under `%LOCALAPPDATA%\Programs\Nabiz\Desktop` for the current user. It creates a Start menu shortcut. It does not add a startup task or a service.

From PowerShell in your download folder, run the following command and compare the value with the one on the [release page](https://github.com/fatihcvs/Nabiz/releases/latest).

```powershell
Get-FileHash .\Nabiz-Setup.exe -Algorithm SHA256
```

If a previous portable preview is open, save its reports and close it before switching. Its language and protected-folder preferences carry over. The preview files stay in place.

</details>

## Detailed guide

The screenshots use example data. Select the sun or moon at the top right to switch themes. Open **About** to choose an accent color and turn page transitions on or off.

### What took up space?

Open **Disk map → Filters** after scanning a folder. Combine a partial filename, category, minimum size and age. Select **Search** for the 500 largest matches. The colored tiles and legend show the distribution of those results.

<p align="center"><img src="docs/images/filters.png" width="870" alt="A filtered disk map with video, archive, image, document and audio totals" /></p>

<details>
<summary><b>Compare scans and review a selection</b></summary>

**Changes** compares the sizes of immediate subfolders, including all their contents. Files at the current level appear as one group. The chart shows the 30 largest absolute changes. Renames can appear as a decrease and an increase. Skipped files can affect totals. A change in size alone cannot tell you which program created a file.

Use **Scan again** on the Changes tab to compare against your previous view. Choose **Save baseline** to keep a reference across restarts. Saved references take priority. Up to eight locations are stored on this PC with folder paths, names, sizes and timestamps. The oldest is replaced when the limit is reached. **Clear saved scans** removes all references. Incomplete scans that hit the item limit and folders with more than 5,000 direct subfolders cannot be saved.

<p align="center"><img src="docs/images/changes.png" width="870" alt="Seven-day example with 13 GB net growth across several folders" /></p>

Use **Delete** beside a file or folder to open the review screen. Confirm **Move to Recycle Bin** only after checking the full path. The scan root is never eligible. Folder moves are limited to 400 total items and require every child to pass the checks. If any child is changed, protected, linked, inaccessible or in use, open the folder and review individual files instead.

For a batch, tick up to 20 eligible files. Choose **Review** to check every full path and remove unwanted selections. Confirm to move them to the Windows Recycle Bin. Nabız checks each file again. A batch can partially succeed. Check the result and rescan if any files were skipped.

</details>

### Smart cleanup

Use **Overview → Smart cleanup** to review older DirectX cache entries and code caches from closed VS Code and Discord apps. Files must have been created and last modified more than 30 days ago. Rebuilding a cache can delay the next launch. Select files carefully because this cleanup permanently deletes the chosen entries after confirmation.

For old installers, choose a downloads folder on the same screen. Review packages and installer filenames at least 30 days old in the disk map. Executables are normally blocked. This specific review allows older EXE names containing “setup” or “install” and excludes names containing “unins”. A filename is only a hint. Review the full path before moving anything to the Recycle Bin.

### Applications and sign-in

**Applications → Startup** offers a reversible switch for supported, explicitly enabled Run entries of the current Windows user. Review the name before confirming. Running apps stay open. If the command or status has changed since you disabled it, use Windows Settings. Other startup sources are managed in Windows.

**Installed apps → Uninstall** opens Windows Installer for a recognized MSI product with a matching name. For other programs, choose the app in Windows Settings. Windows handles removal. Return to **Leftovers** and check the exact app folder name. The read-only review looks for direct matches under local and roaming app data, Program Files and ProgramData. It skips protected paths and limits each match to 30,000 entries. Shared files or personal settings may remain.

### Update a driver or desktop app

**Drivers → Check drivers** lists visible driver offers from the Windows Update service configured on this PC. The installed driver list works offline. A driver offered as optional can be older than your installed driver. Only choose a driver you need. Use **Update** on its row to request administrator approval. A separate instance checks the same offer and revision again, presents any new terms and asks Windows to download and install only that package. It will report if a restart is required. Nabız never requests an automatic restart. Beta drivers and offers identified as BIOS or firmware are left to Windows. The inventory reads the active device version when available. **Driver recovery** links to update history and Device Manager, where Windows may offer a previous driver. Nabız exports and verifies the current driver before starting an in-app driver update. If backup fails, installation stops. See [Microsoft's driver guidance](https://support.microsoft.com/en-us/windows/hardware/drivers/automatically-get-recommended-and-updated-hardware-drivers).

**Software → Check software** uses a recent [WinGet](https://learn.microsoft.com/en-us/windows/package-manager/winget/) from Microsoft App Installer. It shows the installed version, available version and package ID for matching desktop apps. Save your work and close the app before selecting **Update** on a row. Nabız checks the match again, requests the exact ID and version from the winget source and checks the result. Unclear matches are skipped. A missing listing does not mean an app is current. Some upgrades require a vendor installer, license agreement or administrator approval. Open **Installed apps** to review the full desktop inventory.

**Skip this version** hides the exact offer on this PC. New software versions remain visible. Use **Show skipped versions again** on the same page to clear those choices. The app stores at most 300 hashed identifiers per page under your local preferences. Skipping an offer has no effect on system update policies.

The two checks are manual. They may contact Windows Update, the configured WinGet source and, when you install a package, its publisher. No driver or software package is preselected for unattended updates. A successful update adds its category, time and count to the local maintenance history without device or program names.

### Review a queue and recover a driver

**Update all** prepares an editable list of eligible offers. Deselect anything you want to keep, then choose **Start updates** or **Back up and update**. Packages run one at a time. Stop after the current item, or let the queue stop on the first failure, cancellation, uncertain result or restart request. Windows may request approval more than once. Remaining offers can be checked again.

Nabız matches driver offers against hardware and compatible IDs and checks the active device instance. Missing or ambiguous matches, built-in drivers without an exportable package, older or equal versions and unclear version numbers stay out of the queue. Competing offers for the same device also stay out of the queue.

- Choose **Back up driver** in the installed list to make a local copy of an eligible package. Automatic and manual exports check free space, file count, file hashes and catalog signatures. Nabız protects the driver backup directory from its cleanup actions.
- In **Driver recovery**, manage backups or choose **Restore in Windows** for an earlier version on the same device. Nabız checks the stored package and current device before opening Device Manager. Confirm the rollback in Windows, then return and select **Check restored version** to read the active version and device error code. Windows decides which previous driver is available. Restoring is never automatic.
- Backups stay under `%LOCALAPPDATA%\Nabiz\DriverBackups`. Each includes the package, a hashed device identifier, its display name, version, timestamp and verification data. Use **Manage backups** to review them in Explorer. Keep the whole backup folder together.
- **Detailed history** is off by default. Enable it on either updates page to keep up to 100 results on this PC, including device or app names, versions, timestamps and restart requests. Clearing that history leaves the backups intact.

### Alerts and maintenance history

Use the shortcuts on **Overview** or open **Event log**. Alerts are off by default. Choose limits for available disk space, memory use and supported CPU or GPU temperatures. A sustained crossing shows an in-app notice or a tray notification when hidden. CPU checks require LibreHardwareMonitor. Alerts work while Nabız is running.

**Maintenance history** keeps the last 100 actions locally with times, counts and sizes, without filenames. Recycle Bin moves and permanent deletions have separate totals. The observed free-space change during cleanup can include other disk activity. Uninstall requests record the handoff to Windows, even if you cancel there. Use **Clear** to erase the local history.

### Diagnose a slowdown

**Diagnostics → Analysis** shows a snapshot of the last minute. It highlights sustained load, shows average and peak readings, and lists up to three apps at the CPU and memory peaks. The two peaks can occur at different times. Choose **Refresh** to capture a new snapshot.

<p align="center"><img src="docs/images/diagnostics.png" width="870" alt="Diagnostics showing a CPU load spike and the apps active at peak usage" /></p>

<details>
<summary><b>Record a game or task and compare two runs</b></summary>

1. Open **Diagnostics → Recording → Start recording**. Play a game or repeat the task that felt slow.
2. Use the down arrow at the top right to hide Nabız in the system tray. Right-click its icon to mark a stutter. Double-click to reopen the window.
3. Choose **Stop recording**. Select a marker for the preceding 30 seconds, or select **Full recording** to see the entire run.
4. Change one setting and repeat the same task for a similar duration. Compare the averages of both full recordings. A drop from 75% to 60% is a change of −15 percentage points.

Nabız samples system usage about every two seconds for up to one hour per run. It records no video, audio or FPS. A gap over six seconds ends the recording. The two latest runs with at least three readings stay in memory until exit. Choose **Save report** before closing or updating. App names are optional and off by default in these reports.

Repeated activity near a stutter is a clue. Compare several runs before drawing conclusions.

</details>

<details>
<summary><b>Check hardware readings and use the light theme</b></summary>

Open **Diagnostics → Hardware** to see the health status Windows reports for each physical drive. Choose **Refresh** for CPU and drive temperatures. CPU temperature requires a running LibreHardwareMonitor provider. GPU temperature requires a supported NVIDIA sensor. Drive temperature depends on the Windows storage provider and permissions. A dash means that a reading is unavailable.

<p align="center"><img src="docs/images/light.png" width="870" alt="Overview in the light theme with the moon button near the top right" /></p>

</details>

### Maintenance

Choose **Summary** for the next step or **Details** for the numbers behind it. Use **Refresh** after making a change to compare free space during the same session.

<p align="center"><img src="docs/images/maintenance.png" width="870" alt="Maintenance summary with a low-space warning and five independent checks" /></p>

<details>
<summary><b>How Nabız decides what to flag</b></summary>

| Check | What it measures | What you can do |
| --- | --- | --- |
| Storage | Less than 10% of a listed drive is free | Inspect the largest folders |
| Recent load | Three consecutive high readings during the last minute | Open the chart for the affected resource |
| Temporary files | Eligible old temporary files, logs and crash dumps | Review paths before selecting files |
| Startup | Enabled, disabled and unknown Run entries for this account | Review other startup sources in Windows Settings |
| Installed apps | Estimated install sizes and recorded versions | Tick apps you rarely use to review their combined known size |

CPU, memory, GPU and disk activity thresholds are 85%, 90%, 95% and 95%. Missing readings and long gaps interrupt a streak. A few seconds of monitoring may be needed before a result is available.

Installed sizes come from the Windows uninstall registry. The list can be incomplete. You decide which apps are rarely used. Ticking an app only adds it to the current review.

Maintenance reports leave out app names and installed versions by default. The optional checkbox adds startup names and the apps you marked, or the three largest known installations if none were marked.

</details>

### Explore live charts

Select any resource card on **Overview**. In **Advanced**, compare the last 1, 5 or 15 minutes and hover over the graph for individual values.

<details>
<summary><b>Sampling, event history and Focus mode</b></summary>

Readings are taken about every two seconds. A marker records peaks during the preceding 30 seconds. Shorter spikes can fall between readings. Activity during a slowdown can help you decide what to investigate next.

The chart holds up to 15 minutes and the event log holds up to 100 events in memory. Event log exports can include process names. Graphics readings depend on drivers and available counters.

**Focus mode** temporarily lowers CPU priority for selected supported background apps. Voice or streaming apps may respond more slowly. Stop Focus mode or exit normally to restore priorities. After a forced exit you may need to restart the affected apps.

</details>

### Review files safely

**Disk map** and **Duplicates** move eligible files to the Windows Recycle Bin after confirmation. **Cleanup** permanently deletes selected cache and temporary files after a separate confirmation. Use **Cleanup → Protected folders** to exclude important folders and their contents.

<details>
<summary><b>Scan limits, duplicate checks and browser data</b></summary>

- The map uses logical file sizes. Compression and hard links can affect actual disk use. Select **Largest 100** or **File types** to explore. The map stops at 1.2 million items and marks incomplete scans.
- Duplicate scans start at 1 MB by default and stop at 250,000 items. Matching sizes are checked with SHA-256 and a byte comparison. Choose the file to keep before moving another copy. Nabız checks the pair again before moving it.
- Moving a file to the Recycle Bin typically leaves space in use until that file leaves the bin. The move action is restricted to eligible files on fixed NTFS drives and to your profile on the system drive. Links and protected items are excluded.
- Temporary file rules use age limits of 7 days for .tmp, 14 days for .log and 30 days for .dmp. Logs and crash dumps may help with troubleshooting.
- Browser cleanup covers recognized JavaScript and WebAssembly code cache entries in closed Chrome, Edge and Brave profiles. Cookies, history and saved passwords are outside this scan. Pick a 7, 14 or 30 day threshold.

</details>

## Updates

If you installed 1.3.0, [run the latest Setup once](https://github.com/fatihcvs/Nabiz/releases/latest/download/Nabiz-Setup.exe) to get the connection fix introduced in 1.3.1. From 1.3.1 onward, you can update inside Nabız.

A banner appears when a newer release is available. Select **Update now** and confirm to download, verify, install and reopen Nabız. Save any reports first. Choose **Later** to keep working. Go to **About → Check for updates** to check again.

<details>
<summary><b>Network access, update verification and privacy</b></summary>

Automatic app update checks contact the public GitHub Releases API shortly after startup and every 12 hours while the app is open. Switch them off in **About**. GitHub receives normal connection metadata such as the IP address and the Nabız version in the user agent. Nabız sends no measurements, app lists or paths to GitHub. Setup and its detached signature are downloaded only after confirmation. Driver and software scans are separate from the GitHub check.

The updater accepts a newer stable version from this repository. It verifies the exact download locations, size, SHA-256 digest and an RSA signature binding the version and installer digest to the embedded release key. The detached signature protects the in-app update path. Windows publisher signing is separate.

If the check fails, retry later or use the [latest release](https://github.com/fatihcvs/Nabiz/releases/latest). Offline monitoring still works.

</details>

## Uninstall

Restore any startup entries you want enabled. Close Nabız normally, then open **Settings → Apps → Installed apps → Nabız → Uninstall**. Preferences, saved comparisons, history, startup undo records and cached installers remain under `%LOCALAPPDATA%\Nabiz`. Removing that folder also removes these records. You can still manage startup in Windows Settings.

## Build and test

<details>
<summary><b>Build from source with PowerShell</b></summary>

Use Windows x64 with .NET Framework 4.8, the Framework64 C# compiler and Windows PowerShell or PowerShell 7. No external NuGet packages are required.

```powershell
.\build.ps1
.\bin\Nabiz-dev.exe
```

</details>

<details>
<summary><b>Repeat the checks and build a local installer</b></summary>

Run in a local NTFS folder under your Windows profile with a functioning Recycle Bin. Close other copies of the verifier first.

```powershell
.\verify-candidate.ps1 -Runs 5
```

Each run checks live readings and the desktop UI. File removal, restore and priority checks use disposable fixtures and the verifier process. Startup changes use an isolated registry fixture outside Windows startup locations. Driver and software installation tests use simulated providers. Tests avoid changing real drivers and apps. To run read-only online discovery separately, use Verify.exe with --verify-drivers or --verify-software. Verify the complete installation flow on a disposable Windows test machine with a recovery plan before publishing. The suite stops on a failed or skipped check or a change to the inputs. Keep the generated logs and screenshots private because they can contain real process names and paths.

Before publishing an update, exercise the live HTTPS connection and signature verification against the current public release with the new verifier. Supply a trusted local copy of the currently published installer.

~~~powershell
.\checks\YOUR-RUN-DIRECTORY\bin\Verify.exe --verify-feed .\previous\Nabiz-Setup.exe
~~~

With Inno Setup 6 installed, pass the evidence directory printed by the verifier.

```powershell
.\package.ps1 -Evidence .\checks\YOUR-RUN-DIRECTORY -Compiler "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

Local builds cannot sign official releases. The optional maintainer signing step requires the matching private key in the Windows key store. Only the public key belongs in this repository.

</details>

## Feedback

[Report a problem](https://github.com/fatihcvs/Nabiz/issues) with your Windows version, the Nabız version and the steps to reproduce it. Remove identifying information from screenshots and reports before sharing.
