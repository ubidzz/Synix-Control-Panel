# 🛸 Synix Control Panel

### **Easy Personal Game Server Hosting for Windows**

[![Latest Release](https://img.shields.io/github/v/release/ubidzz/Synix-Control-Panel?style=for-the-badge)](https://github.com/ubidzz/Synix-Control-Panel/releases/latest)
[![WinGet](https://img.shields.io/winget/v/ubidzz.Synix?style=for-the-badge&color=blue&label=WINGET)](https://github.com/microsoft/winget-pkgs/tree/master/manifests/u/ubidzz/Synix)
![Language](https://img.shields.io/badge/Language-C%23-blue.svg?style=for-the-badge&logo=c-sharp)
![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-lightgrey.svg?style=for-the-badge&logo=windows)
![Privilege](https://img.shields.io/badge/Admin-Not%20Required-blueviolet.svg?style=for-the-badge)
[![Supported Profiles](https://img.shields.io/badge/Game%20Server%20Profiles-300-00c8ff.svg?style=for-the-badge)](docs/Game-List.md)
[![CodeQL](https://img.shields.io/badge/Security-CodeQL-2088FF?style=for-the-badge&logo=github)](https://github.com/ubidzz/Synix-Control-Panel/security/code-scanning)
[![License](https://img.shields.io/badge/License-Personal%20Use-red.svg?style=for-the-badge)](https://github.com/ubidzz/Synix-Control-Panel/blob/master/LICENSE.md)
[![Donate with PayPal](https://img.shields.io/badge/PayPal-Donate-0079C1?style=for-the-badge&logo=paypal&logoColor=white)](https://www.paypal.com/donate/?hosted_button_id=FAHU6EH6BX9J8)
[![Discord](https://img.shields.io/badge/Discord-Join%20the%20Community-5865F2?style=for-the-badge&logo=discord&logoColor=white)](https://discord.gg/WduKEU3j8s)
[![YouTube](https://img.shields.io/badge/YouTube-Watch%20the%20Showcase-FF0000?style=for-the-badge&logo=youtube&logoColor=white)](https://youtu.be/EcVLT4kgdb8)
[![Downloads](https://img.shields.io/github/downloads/ubidzz/Synix-Control-Panel/total?style=for-the-badge&logo=github)](https://github.com/ubidzz/Synix-Control-Panel/releases)

**Synix Control Panel makes hosting personal game servers approachable for people who do not want to learn command-line tools, write batch files, or manually manage SteamCMD.**

Choose a server profile, enter the settings you want, and let Synix handle installation, startup commands, updates, monitoring, backups, and common maintenance tasks from one Windows application.

- **No subscription is required.**
- **No paid server-instance slots are required.**
- **No permanent administrator access is required.**
- **Your servers and settings stay on your own computer.**

> Synix is built for personal, non-commercial game-server hosting. The number of servers you can run is determined by your computer, storage, network, and the requirements of each server.

## 🚀 Why Use Synix?

Running a dedicated server normally means finding the correct Steam App ID, installing SteamCMD, building startup commands, tracking ports, watching processes, and maintaining backups yourself. Synix brings those jobs together behind a straightforward desktop interface.

| Without a Server Manager | With Synix |
|---|---|
| Install and configure SteamCMD manually | SteamCMD is checked and installed automatically |
| Search for App IDs and startup arguments | Select from 300 built-in server profiles |
| Write and maintain batch files | Configure the server through normal forms and controls |
| Watch Task Manager for crashes | Use built-in process and resource monitoring |
| Remember updates, backups, and restarts | Enable automatic maintenance options per server |
| Move server files and settings by hand | Export, verify, and import your Synix installation |

## 🕹️ How Synix Works

1. **Install or open Synix.** Choose the MSI, WinGet, or standalone version.
2. **Add a server.** Select a supported profile and give the server a name.
3. **Choose your settings.** Enter ports, player limits, passwords, map options, and other available settings.
4. **Install and start.** Synix prepares the files, runs the required tools, launches the server, and begins monitoring it.

Synix keeps the management experience local. The main Synix data folder is `C:\Synix`, while custom game-server locations can be placed on another SSD, NVMe drive, or storage folder.

## 💾 Install Synix

Use only the [official Synix GitHub releases](https://github.com/ubidzz/Synix-Control-Panel/releases)
or [synix.info](https://synix.info) to obtain Synix. Copies supplied by other websites
are not verified by Jason Turner and may be unsafe, modified, outdated, or bundled
with unwanted software. Listing Synix, linking to GitHub, or offering a download
does not give another site ownership, authorization, or official status. Synix
belongs to Jason Turner; hosting, mirroring, proxying, repackaging, or wrapping
downloads requires prior written permission. See the [license](LICENSE.md#12-official-download-sources).

WinGet is an approved installation method when the `ubidzz.Synix` package downloads
the unmodified installer directly from the official GitHub releases.

### Option 1: WinGet

Open Command Prompt or PowerShell and run:

```powershell
winget install --exact --id ubidzz.Synix
```

To uninstall:

```powershell
winget uninstall --exact --id ubidzz.Synix
```

### Option 2: Windows Installer

Download **`SynixSetup.msi`** from the [latest release](https://github.com/ubidzz/Synix-Control-Panel/releases/latest).

The MSI version:

- Installs Synix for the current Windows user.
- Provides a setup wizard with the full [Synix license agreement](LICENSE.md) and an application-folder picker. The agreement checkbox starts unchecked; users must accept the terms before the wizard allows them to continue.
- Defaults to `%LocalAppData%\Programs\Synix`; updates remember the chosen application folder.
- Shows **Install Synix** when no copy is installed, **Repair or Uninstall** for the same version (including a rebuilt MSI), and **Update Synix** only when the installer is newer. Older installers cannot replace a newer installed version.
- Adds Synix to the Start Menu.
- Adds Synix to the Windows Apps list.
- Supports normal Windows installation, upgrade, and uninstall behavior.

The installer location applies **only to the Synix application**. Existing game servers,
worlds, saves, configurations, backups, and Synix data stay at their existing paths.
Choosing an app folder during a fresh installation does not move or recreate server data.
Updates and repairs reuse the registered app folder, including silent WinGet and in-app
updates. To change an existing app's location, choose app-only uninstall and then install
in the new folder; keep the server list and server data.

For a republished MSI with the same displayed version, **Repair** uses the application
files embedded in that new installer and replaces the previous app registration. It does
not launch a repair of the overwritten original MSI. The exact installed MSI still uses
normal Windows maintenance. Repair keeps app settings, the server list, game servers,
and backups. Unattended repair of a rebuilt package requires `SYNIX_REPAIR_CONFIRMED=1`;
without that explicit choice, setup stops before changing anything. Windows Installer's
registered package cache is still required: an already damaged or deleted cache may need
the matching original installer to recover.

Interactive uninstall defaults to **app only**. It removes the installed program, shortcuts,
app registration, this copy's startup entry, app cache, recognized temporary files, and
app preferences for this installation's current and older versions. It keeps **all of
`C:\Synix`**, default and custom game-server folders, server configurations, prerequisites,
backups, and server recovery files. Close Synix before uninstalling; app-only removal does
not require stopping the game servers.

In particular, **`C:\Synix\SynixData\servers.json` is preserved unchanged**. This is the
server list and saved server settings, not the disposable application preferences.
When Synix is reinstalled, it loads that existing list automatically, including servers
at custom locations, even if a different application folder is chosen. Reinstall under
the same Windows account to continue using the saved, Windows-protected passwords.
The game folders and supporting Synix server data remain in their original locations;
there is no need to add or download those servers again.

The optional **app, managed servers, and Synix data** removal shows the exact paths first.
If known server backups or recovery copies exist, a separate **delete backups** option is
shown and starts **unchecked**. Default, current custom, and historical backup locations
recorded in this installation's preferences are checked. Keeping backups also protects
them when nested inside a server or data folder. Backup selection changes require a new
acknowledgement, followed by a separate permanent-deletion confirmation.

Stop all game servers before choosing server removal. Unregistered server folders, other
servers' backup folders, and shared parent folders are not swept. Unknown locations and
backups saved elsewhere are not guessed or searched across the disk. Unsafe, linked,
unreadable, or changed locations block removal instead of broadening its scope. Interrupted
server-restore copies retain their recovery records unless explicitly selected for removal.
Only known, empty app containers are pruned; Windows-managed caches, other users' profiles,
other installations' registrations, and shared system components are left alone.

Silent uninstalls perform app-only cleanup and keep server data and backups. Upgrades and
repairs never run this cleanup. Data deletion cannot be rolled back if Windows later fails
to uninstall the application.

### Option 3: Standalone

Download **`Synix.Control.Panel.exe`** from the [latest release](https://github.com/ubidzz/Synix-Control-Panel/releases/latest) and run it from any folder.

- No installation is required.
- The executable can be placed wherever you prefer.
- Synix server data remains stored separately inside `C:\Synix`.
- In-app updates download the standalone EXE and replace the running copy in its existing folder; they do not install the MSI, even when another Synix copy is installed elsewhere.
- Installed-copy detection uses the registered application folder, including custom locations. If a release lacks the correct standalone download, Synix does not substitute an installer.

> **.NET 11 is included with Synix.** Official Windows releases are self-contained and package the required .NET 11 runtime inside the published Synix executable, so users do not need to install .NET separately. `SynixSetup.msi` contains that same self-contained executable. Bundling the runtime increases the application's size; the MSI download can remain smaller because the installed executable is compressed inside the installer.

> **Upgrading from v1.0.20 or earlier:** Older installed releases used the Inno Setup `SynixSetup.exe` installer. Uninstall that installed version first, then install `SynixSetup.msi`. This does not remove the servers and settings stored inside `C:\Synix`.

## ✨ Designed for Normal Windows Users

Synix is intended to make common server-management jobs understandable without hiding important information from the user.

- **Guided server setup:** Configure supported servers without building every command manually.
- **Central dashboard:** Install, start, stop, update, back up, and monitor servers from one place.
- **Automatic SteamCMD setup:** Synix downloads and configures SteamCMD when it is missing.
- **Clear status information:** See whether a server is stopped, starting, running, updating, or experiencing a problem.
- **Built-in help:** Learn about setup, ports, networking, backups, updates, watchdog behavior, and supported server options inside the application.
- **No artificial instance limit:** Synix does not charge for or restrict the number of server entries you create.

## 🎮 300 Built-In Server Profiles

Synix includes **300 built-in dedicated game-server profiles**, with additional profiles and corrections added over time.

Popular profiles include:

| Game | Game | Game | Game |
|---|---|---|---|
| **7 Days to Die** | **ARK: Survival Evolved** | **ARK: Survival Ascended** | **Arma 3** |
| **Arma Reforger** | **Conan Exiles** | **Core Keeper** | **DayZ** |
| **Dune: Awakening** | **Enshrouded** | **Garry's Mod** | **Icarus** |
| **Palworld** | **Project Zomboid** | **Rust** | **Satisfactory** |
| **Soulmask** | **Space Engineers** | **Squad** | **Stationeers** |
| **Terraria** | **Unturned** | **Valheim** | **V Rising** |

See the [generated game list for this branch](docs/Game-List.md), including SteamCMD download IDs, branch selectors, and account requirements. The list and profile count are generated from Synix's game database; catalog inclusion is not a live-server certification.

### Server history and backup status

- Select a server and choose **Server history** in the Activity & Diagnostics panel or the server menu. Search by activity or date, or show only failures and warnings.
- History saves per-server startup checks, tracked processes, normal/forced shutdown results, connection-probe results, errors, update results, backup locations/results, restores, and lifecycle events across app restarts. Select an entry to read and copy its full details. Up to 1,000 recent entries are retained, within a 512 KiB limit per server. Detailed records begin with this build; existing basic events remain readable and old text logs are not converted.
- Records contain timestamps, translated message identifiers, and sanitized diagnostic details. Known passwords, credentials, webhook URLs, and labeled secrets are removed before saving; launch commands, raw console output, and configuration documents are excluded. Records stay in `C:\Synix\SynixData\ActivityHistory`. History follows the server installation folder, so renaming a server keeps its history; moving the server to a different folder starts a separate history.
- The dashboard's **Backups** column shows the age of the latest completed backup and highlights failed attempts, missing backups, and backups older than seven days. Hover over the cell for dates and details. Files without a completion receipt are shown as unverified.
- Backup status checks local files and receipts in the current and default backup folders in the background. It does not run a new integrity check, create backups, or change retention settings. Use the existing backup manager to verify an archive or restore it.

### Appearance

Open **Synix Settings → General** to switch between light and dark mode. Choose a **Synix, Graphite, Ocean, Forest, Violet, or Sand** theme, keep its default accent or select **Teal, Blue, Violet, Rose, Amber, or Green**, and choose **Rounded** or **Square** controls. Changes apply immediately to open windows and are remembered when Synix restarts. **Reset theme** restores the original Synix colors and rounded controls without changing your light/dark preference. Appearance settings only affect Synix, not game configuration or server files.

### Optional 3D Hologram plug-in

The EXE and MSI include the full dashboard. For the [compact 3D view](docs/Hologram-Mode.md), open **Settings → General → Hologram mode** and select **Install Hologram**. Synix downloads the matching plug-in from **synix.info**. Choose folders or miniature servers, then close Settings and click the diamond beside Help or press **Ctrl+Shift+H**. Select **Remove Hologram** in the same settings to uninstall it. Synix keeps your servers and preferences.

### Optional Synix Firewall plug-in

Open **Settings → General → Synix Firewall** and choose **Install Firewall**. The plug-in starts in the system tray with Synix. Right-click the tray shield and choose **Exit Firewall** to stop monitoring while the Control Panel and servers keep running. If you also use standalone Firewall v0.1.12 or later, only the first copy runs. The **Firewall** button and **Ctrl+Shift+F** open that copy. When you exit standalone, the installed plug-in starts automatically. Synix downloads compatible plug-in updates automatically and applies them on restart. See the [plug-in guide](docs/Firewall-Plugin.md) for installation, privacy and removal.

### Interface languages

Synix includes 155 offline language and writing-system options, including English. Each catalog contains all 4,680 current interface and help-text entries. The [language coverage inventory](docs/Language-Coverage.md) lists every included catalog and the remaining Windows/.NET targets. Separate writing systems, such as Serbian Latin and Cyrillic, have their own catalogs; regional aliases are not counted as additional translations.

Choose a language in Synix Settings. History, backup status, recovery instructions, and the offline Help Center are included in every catalog. General settings cards adapt to wrapped translations, language selectors fit long names, and interface captions and help text support right-to-left reading. Game names, user-entered values, file paths, and technical log files are not translated. The expanded catalogs include machine-assisted translations. Complete catalogs can be added before native-speaker review, and community wording corrections are welcome; complete key coverage does not certify accuracy.

The language roadmap targets all Windows/.NET languages and separate writing systems. See the [language coverage inventory](docs/Language-Coverage.md) for current catalogs and remaining translation/layout work. Only complete catalogs appear in the language picker; the target list is not a claim that all languages are already translated.

> Dedicated servers change over time. A profile may need updated arguments after a game or server update. Synix records locally verified install, start, stop, and monitoring results to help identify what has been tested on your computer.

## ⛏️ Minecraft Java and Bedrock

See the [Minecraft setup and content guide](docs/Minecraft.md) for screenshots, server choices and recovery steps.

Select **Add Server → Minecraft server → Choose server type**. Synix opens the Minecraft Control Center after installation. For an existing server, select it on the dashboard and click **Minecraft panel**. You can check player counts, ports and uptime, open the console, manage worlds, and restore changes from this window.

- Separate Java and Bedrock setup, installation, importing, ports, icons, configuration, and connection guidance.
- Pick your Minecraft release in **Server identity → Game Version**. Under **Minecraft Runtime**, choose the edition and loader. Synix lists compatible loader builds and the required Java version. Java supports Vanilla, Fabric, Quilt, Forge, NeoForge, Paper, Purpur and Folia.
- With NeoForge selected, open **Game Version** to see which releases have stable or beta builds. **Loader Version** lists stable builds first. Switching loaders keeps your chosen Minecraft release until you change it.
- For Java loaders and plugin servers, Synix checks the selected build against the Minecraft release before Review and again during installation. If a saved build is missing or unsupported, choose a matching **Loader Version** to continue. Selecting **latest** saves the exact release shown at Review. Vanilla and Bedrock require no loader build.
- Install the server before adding a modpack. Match its game and loader versions to the pack's requirements. Back up an existing server before changing its runtime.
- Stop the server and open **Add content** or go directly to **Server Options → Mod & Plugin Manager**. The content library shows categories for your server type. Use **Browse Modrinth** for matching releases, **Choose files** for JARs and ZIPs, or **Choose folder** to import a folder of JARs. You can drag and drop a group of JARs and simple add-on ZIPs for one review and one undo. Import each full modpack separately.
- **Mods and plugins** go to `mods` for Fabric, Quilt, Forge and NeoForge or `plugins` for Paper, Purpur and Folia. Folia requires a plugin to declare support. You can include required dependencies when downloading individual mods or plugins. Select an installed JAR to disable or enable it.
- **Modpacks** accept Modrinth packs and supported server ZIP files. Check the Minecraft version and loader before importing. The library lists the installed mods individually.
- **Data packs** go in the active Java world's `datapacks` folder. For **Bedrock**, import a `.mcpack`, `.mcaddon` or ZIP to register behavior and resource packs with the active world.
- **Shaders** go in the player's local Minecraft profile. Choose that folder, then select the shader in a compatible client such as Iris. **Resource packs** can go in that same profile or be offered when players join a Java server. Sharing requires an HTTPS link to the exact ZIP. Synix can use the Modrinth link or a link you supply. Requiring players to accept the pack is optional.
- Review each change before installing. Use **Change recovery** to undo server file changes. Player files stay separate from the server history. Synix leaves existing player files in place.
- Synix checks declared dependencies, game and Java versions, loader compatibility, duplicate IDs and client-only mods. These checks cannot predict every runtime conflict. CurseForge manifests with remote files require an approved `SYNIX_CURSEFORGE_API_KEY` and permission to distribute the files. The author's full server ZIP is the simplest option.
- Installation of Microsoft's official Bedrock Dedicated Server package.
- Managed `server.properties` and Bedrock configuration values for names, ports, maximum players, worlds, seeds, RCON, supported local-management settings, and native game modes.
- Native **Survival**, **Creative**, and **Adventure** choices instead of generic PVE/PVP values.
- A local Minecraft Server Console that works with Synix-managed hidden windows, supported localhost management, or optional RCON.
- Prepared commands for announcements, player lists, moderation, operators, allowlists, world time, weather, saving, help, and clean shutdown.
- Player-name management when the selected Java server exposes an authenticated local management or RCON channel.

## 🧩 Mod & Plugin Manager

Synix uses game and framework profiles instead of maintaining a database of every individual mod. Initial support includes Rust Oxide/uMod files, Minecraft mod and plugin folders, 7 Days to Die mod packages, ARK: Survival Evolved Steam Workshop IDs, and ARK: Survival Ascended provider mod IDs.

- Discovers add-ons already installed in supported folders.
- Imports supported local files and ZIP packages through guarded staging.
- Opens supported external catalogs in the user's browser; Synix does not download catalog files or require catalog API credentials for those links.
- Records SHA-256 values and rollback information for changes made by Synix.
- Blocks unsafe archive paths, symbolic links, disguised libraries, prohibited executable or script types, oversized packages, duplicate destinations, and confirmed antivirus detections.
- Treats an unavailable or inconclusive Microsoft Defender review as a warning instead of claiming that malware was found.

> Mods and plugins execute with the game server's Windows permissions. A clean scan cannot prove that third-party code is trustworthy. Install add-ons only from sources you trust, and run Synix with standard Windows permissions.

## 🧠 Server Management and Automation

### Installation and Updates

- Installs supported Steam servers through SteamCMD.
- Handles anonymous or authenticated SteamCMD installation workflows when required.
- Checks for missing SteamCMD components automatically.
- Supports `Update on Start` for servers that should be checked before launching.
- Can validate and repair supported server installations through SteamCMD.
- Keeps the Synix application updated through its dashboard update button.
- Supports standalone, MSI, and WinGet installation types.
- Verifies downloaded Synix updates before applying them and can roll back a failed update.

### Starting and Stopping

- Builds the required startup command from the selected profile and user settings.
- Tracks the server from `Starting` to `Running` instead of assuming a launched process is ready.
- Sends a normal close request first so supported servers have time to save.
- Tracks the complete verified process group and uses a staged process-tree fallback when a server cannot close normally.
- Prevents duplicate launches and common port conflicts.
- Allows a startup attempt to be cancelled without creating a restart loop.
- Keeps a private local command channel for supported Minecraft servers even when their command window is hidden.

### Monitoring and Recovery

- Displays overall and per-server CPU and memory information.
- Resource Monitor and Live Process Details show an expandable parent-to-worker process tree. Each process keeps its own CPU/RAM readings, and totals include collapsed workers. Click a parent process or use Left/Right or Space to expand or collapse its workers.
- Monitors running server processes through the Synix Watchdog.
- Can record crashes and begin configured recovery behavior.
- Uses A2S, TCP, UDP, HTTP, process, or socket checks where supported.
- Supports Discord webhook notifications for server lifecycle and maintenance events.
- Helps prevent new server launches when the host is already under heavy resource pressure.
- Can use an optional background agent at Windows sign-in for scheduled monitoring without leaving a ghost Synix process after an explicit shutdown.

## 💾 Backups, Transfers, and Password Protection

- **Backup on Start:** Create a server backup before a manual launch.
- **Custom backup locations:** Store backups on another drive or folder.
- **Scheduled maintenance:** Configure server restarts for selected days and times.
- **Encrypted Synix export:** Package `C:\Synix` into a password-protected transfer file for another PC.
- **Normal export option:** Create an unencrypted package when speed and temporary disk usage matter more than package privacy.
- **Size and free-space checks:** Review estimated package size, working-space requirements, and approximate time before transferring.
- **Package verification:** Check a transfer package before importing it.
- **Crash-safe importing:** Stage changes and automatically roll back incomplete imports when possible.
- **Protected Synix passwords:** Passwords and Discord webhooks saved by Synix are protected for the current Windows user.
- **Automatic migration:** Older plaintext Synix records and legacy server-data formats are upgraded when loaded.
- **Migration backup:** Before a server-data schema upgrade is saved, Synix preserves the original file as `servers.json.before-data-v<version>.bak`.

> Some game servers require passwords in their command line or configuration files. Synix protects its own saved values, but it cannot change how third-party game-server software stores or receives those values.

## 🌐 Networking Assistance

- Checks for duplicate ports in Synix and ports already being used by Windows processes.
- Tests local server connectivity and supported public connection paths.
- Explains common NAT hairpinning and router-loopback behavior.
- Queries player counts and server information through A2S where supported.
- Uses fallback checks for servers that do not provide a normal A2S response.
- Manages `steam_appid.txt` for profiles that require a Steam API handshake.

> Games that expose server discovery only through Epic Online Services may show **N/A** for player counts and hide unsupported Player Management or LAN/WAN connection-test actions. Synix does not ask normal users to provide EOS integration data that is not available through the normal server installation.

### Synix Network Guard

Network Guard watches for unusual bandwidth and resource conditions that may affect the host computer. It is aware of SteamCMD activity to reduce false warnings during large installations and updates.

> **Network Guard is an experimental warning system. It is not a firewall and cannot block or stop a DDoS attack.**

## 🛡️ Standard-User Design

Synix is designed to run as a normal Windows user for routine server management.

- Normal server installation and management do not require Synix to remain elevated.
- Server files stay organized under `C:\Synix` or a location selected by the user.
- Optional Windows-level actions can request permission only when Windows requires it.
- Local-only use does not upload your server list. If you enable remote management, Synix sends the limited status summaries described below; game-server passwords and configuration-file contents stay on the hosting computer.

## 🔒 Optional Remote Access and Privacy

Use [Synix Manager](https://manager.synix.info/) to manage computers you explicitly pair and approve in the Synix app. Remote access is optional; local server management does not require an account. The public activity counter is a separate setting.

**Synix does not sell, rent, trade, or disclose account, computer, remote-activity, or server information to advertisers or data brokers, and does not use it for targeted advertising.**

- **Your server files stay local.** Synix does not automatically upload game worlds, configuration-file contents, backup-archive contents, raw console output, or saved game-server passwords. Backup and restore run on the paired PC. The website displays backup names, dates, sizes, and status when needed, not the files themselves. Commands you type on the website are relayed to the game, including anything sensitive you put in their text.
- **Protected game-console input.** Unlocking requires the current account password and fresh authenticator/passkey verification; accounts requiring both must complete both. Approval lasts three minutes for one server run. Synix-generated Minecraft Java launchers and direct Bedrock servers use a private game input pipe and an open Synix console window. PIDs stay on the PC. Custom launch scripts, recovered consoles and unsupported games stay locked. Stop, restart, closing the console or disabling its setting invalidates the run; disconnecting or hiding the website tab locks that tab. Regular server-action buttons keep their existing sign-in requirements. See [game-console commands](docs/Remote-Console.md).
- **Limited storage is necessary.** The service stores your chosen username, protected authentication records, approved computer identities, and connection/security records. While you view the manager, it receives limited server status and combined CPU/RAM readings for running game servers on each paired computer (including tracked launchers and workers). The larger usage cards exclude other applications and Windows, and both are zero when all game servers are stopped. Each computer card separately shows whole-computer CPU, used/total RAM, and average network send/receive speeds, including LAN traffic. Network identifiers, addresses, packet contents, and browsing destinations are not uploaded for these readings. This is not a zero-storage service. Avoid sensitive information in computer names, server names, and backup filenames.
- **Short-lived operational records.** New readings replace old ones; snapshots become eligible for cleanup after 15 minutes without replacement. Remote actions and backup-choice metadata become eligible after 24 hours, and security/recovery events and failed sign-in alerts after 90 days. Failed attempts retain at most 100 recent groups. Cleanup occurs on later requests; these are not exact physical-erasure deadlines.
- **Owner verification.** Sign-in requires a password plus a passkey or authenticator. Password changes, website unpairing, and account deletion require fresh verification. Accounts requiring both methods still require both. Recovery from an approved paired PC never removes or bypasses those methods.
- **Your controls.** Sign out, revoke sessions, unpair in the app without a website login, or delete the manager account. These actions do not remove local game servers or backups. Account deletion removes the account and associated remote records from the active database; provider logs/backups and short-lived abuse-prevention records can have separate retention.
- **Browser and hosting disclosure.** Manager login tokens stay in the current tab's memory, not browser storage or Synix login cookies. Hosting/security providers can process connection information and set their own cookies. HTTPS protects traffic in transit; the hosting service processes the permitted data. Security safeguards reduce risk but do not guarantee protection against every attack or a compromised device.

The optional public counter sends a random session signal every **10 minutes**, stops counting after **15 minutes** without a signal, and makes inactive records eligible for cleanup after **30 minutes**. It publishes only an aggregate count and is not linked to manager accounts.

Read the complete [remote-access privacy and security notice](LICENSE.md#14-remote-access-privacy-and-security), also public on the [Synix website](https://synix.info/license/#14-remote-access-privacy-and-security). Account/pairing retention, password recovery, provider processing, and deletion limits are explained there.

## 🔐 Windows SmartScreen Notice

Synix is an independently developed application and does not currently have a paid code-signing certificate. Microsoft Defender SmartScreen may therefore show a warning while a new release builds reputation.

- Obtain Synix only through the [official GitHub releases](https://github.com/ubidzz/Synix-Control-Panel/releases) or [synix.info](https://synix.info).
- Confirm that the download came from the official Synix project.
- If SmartScreen provides the option and you trust the download, select **More info** and then **Run anyway**.
- Do not disable Windows security features solely to run Synix.
- Report unexpected security warnings so they can be investigated.

## 🧪 Compatibility and Community Testing

Synix includes automated tests and release-readiness checks, but one developer cannot test every supported server after every game update.

The Synix developer used AI to help build the game database, research server startup arguments, and generate the original built-in Help file (`HelpGUI.cs`).

If a server fails to install, start, stop, update, or report its status correctly:

1. Open **Settings → Report a Problem** in Synix.
2. Select the action that failed.
3. Review the generated report and remove anything you do not want to share.
4. Submit it through GitHub, copy it for Discord, or open the community support links.

Reports can also be submitted through:

- [GitHub Issues](https://github.com/ubidzz/Synix-Control-Panel/issues)
- [Synix Discord](https://discord.gg/WduKEU3j8s)

Please include the correct startup arguments or a link to official server documentation when you know the solution. Never include passwords, authentication tokens, Discord webhooks, or other private information.

## 📚 Built-In Help

The Synix knowledge base is included directly in the application and covers:

- First-time setup and dashboard controls
- Server installation and configuration
- Ports and port forwarding
- Local and public connection checks
- NAT hairpinning
- Steam server queries
- Backups and updates
- Scheduled maintenance
- Discord webhooks
- Watchdog and Resource Guard behavior
- Windows Firewall and SmartScreen
- Game-specific guidance

## 💻 Technical Overview

- **Application:** C# with .NET 11 and Windows Forms
- **Build tools:** .NET 11 SDK, selected by `global.json`, with updated Visual Studio 2026 or the .NET command line
- **Architecture:** Shared, asynchronous server-management engine with a local desktop interface
- **Game definitions:** Strict embedded JSON profiles with validated capabilities and no arbitrary script, plugin, assembly, or DLL loading
- **Controller selection:** Manifest-driven built-in lifecycle, console, configuration, and player controllers
- **Installer:** WiX-based per-user MSI
- **Distribution:** GitHub Releases and WinGet
- **Publishing:** Self-contained .NET 11 Windows x64 single-file executable; the runtime is included with both the standalone application and `SynixSetup.msi`
- **Desktop data:** Local versioned JSON persistence with sequential migrations and pre-migration backups; no local SQL database required. The optional remote manager has a hosted database for the limited records described in the privacy notice.
- **Password protection:** Windows user-bound encryption with portable encrypted transfer support
- **Monitoring:** Windows process, CPU, memory, socket, and WMI integration
- **Networking:** A2S and additional UDP, TCP, HTTP, and local process checks
- **Quality checks:** Automated tests, CodeQL scanning, package hashes, and a release-readiness report

Official Synix release packages include the .NET 11 runtime and do not require users to install .NET separately. Developers build Synix with the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0). The repository's `global.json` selects SDK 11.0.100 or a later stable .NET 11 feature band. Source builds and tests run on the .NET 11 Windows Desktop Runtime.

For local releases in Visual Studio 2026, use a Folder publish profile targeting **Desktop → Synix → Publish**. Keep the EXE, MSI and release manifest together there. Synix stages the build under `obj` while it runs the release checks and cleans up that temporary copy afterward. Keep full builds out of `artifacts`.

## 🖼️ Gallery

<img width="1430" height="891" alt="image" src="https://github.com/user-attachments/assets/19313d7e-a475-4f7e-9363-653c50ffc718" />
<img width="1180" height="780" alt="image" src="https://github.com/user-attachments/assets/c75e2514-79a2-4069-9b9b-a2d247ed244c" />
<img width="1180" height="760" alt="image" src="https://github.com/user-attachments/assets/b9b0931d-0396-49c0-a64b-66242ce69a6c" />
<img width="1100" height="720" alt="image" src="https://github.com/user-attachments/assets/2d18f9fb-4c29-4b20-9c3b-4ed4485ce7cf" />
<img width="1200" height="780" alt="image" src="https://github.com/user-attachments/assets/ef720d72-d0f8-4804-8cdc-0b0297c628e2" />
<img width="1180" height="760" alt="image" src="https://github.com/user-attachments/assets/de6bf296-504b-4eac-a9fe-ef36b0c172c8" />


## ❤️ Support Synix

Synix is developed independently and made available for personal use without a subscription.

- [Join the Synix Discord](https://discord.gg/WduKEU3j8s)
- [Report a problem or request an improvement](https://github.com/ubidzz/Synix-Control-Panel/issues)
- [Donate through PayPal](https://www.paypal.com/donate/?hosted_button_id=FAHU6EH6BX9J8)
- [Watch the video showcase](https://youtu.be/EcVLT4kgdb8)

## 📄 License

Synix Control Panel is source-available for **personal, non-commercial use** under the [Synix Limited Proprietary License](LICENSE.md). The license includes the privacy notices for the activity counter and remote access.

You may view the source and make private personal modifications. Redistribution, public modified releases, rebranding, and commercial use require written permission from the copyright holder.

The U.S. Copyright Office approved the amended claim for the original, human-authored code in the submitted version of Synix. The claim excludes AI-generated code and does not extend to later additions.

---

**Synix Control Panel — spend less time maintaining commands and more time running your servers.**
