# Synix Firewall plug-in

Synix Firewall is an optional Windows connection monitor. It opens inside the running Synix Control Panel process. Switching views keeps your servers, dashboard selection and ongoing jobs in place.

## Install

1. Open **Settings → General → Synix Firewall**.
2. Choose **Install Firewall**. Keep Settings open while Synix downloads and verifies the latest compatible release from synix.info.
3. Monitoring normally starts in the system tray as soon as installation finishes and each time you launch Synix. Close Settings and click the shield in the tray, choose **Firewall** on the dashboard or press **Ctrl+Shift+F**.

Right-click the shield in the Windows system tray to **Open Synix Firewall** or **Exit Firewall**. Exiting stops the plug-in for this session and leaves the Control Panel, servers and Windows Firewall rules in place. To restart monitoring, choose **Firewall**, press **Ctrl+Shift+F** or relaunch the Control Panel.

## Using the standalone app

Only one Firewall runs at a time in your Windows session. This also applies when either window is hidden or minimized.

- If standalone Firewall v0.1.12 or later starts first, Synix skips the plug-in and its tray icon. **Firewall** and **Ctrl+Shift+F** bring up the existing standalone window. When you exit standalone from the tray, Synix starts the installed plug-in in the background.
- If the plug-in starts first, launching the standalone EXE exits quietly, including at Windows sign-in. Open the plug-in from the dashboard or tray. To switch to standalone, right-click the plug-in shield, choose **Exit Firewall**, then run the EXE.
- Without the plug-in installed, you can run standalone alongside the Control Panel.

## Automatic updates

Synix checks for Firewall updates at startup and every 20 minutes while the plug-in is installed. Choose **Check for updates** on the Firewall card to check immediately. A verified update is ready the next time you open Synix. If the network is unavailable or verification fails, your current version keeps running. You can use it offline.

The first install is optional. Removing Firewall stops automatic checks. The standalone Windows application has separate startup and window settings.

## Switch views

- Hover over **Firewall** to check its status. **●** means monitoring is live, **Ⅱ** means it is paused, and **!** means there are unread security alerts or the monitor is unavailable.
- **Firewall** hides the dashboard once the monitor has rendered. The dashboard stays available if opening fails.
- **Back to Synix** returns to your dashboard. The monitor keeps its current page, history, watchlist and pause state. Live sampling continues in the background unless paused.
- **Pause** suspends sampling. Select **Resume** to restart it.
- **Close (X)** on Firewall returns to the dashboard and ends administrator access. Regular monitoring continues with the same activity history. To end it, right-click the tray shield and choose **Exit Firewall**.

## Monitoring and privacy

The installed plug-in starts a lower-priority background process using the same Synix executable. It reads TCP and UDP tables, adapter counters and the firewall drop log. It starts without opening a window or asking for administrator access. Connection sampling continues every two seconds while the dashboard is minimized or in Hologram mode. No Windows startup service is installed.

In Firewall, choose **Settings → Dashboard performance → Low power** to stop map animations and update the graph every two seconds while keeping connection checks and alerts active. **Live** shares one refresh cycle across the map and charts. It slows down when you switch applications and stops fast updates when you hide or minimize Firewall. Both editions use the same saved preference.

The monitor reads Windows connection tables and counters. **Active UDP** shows traffic rates by default. **Enable UDP details** uses the approved firewall session to identify recent UDP peers. Choose **Stop UDP details** or close the firewall to stop the observer. Monitoring alone makes no changes to Windows Firewall rules.

The plug-in shares the standalone firewall's location preferences and IP database. When you first open the Firewall window, automatic marker detection contacts ipify to find your public IP if enabled. Locations are looked up locally. To choose the marker yourself, open **Settings** inside the firewall and use the manual city option.

## Alerts and firewall rules

Start Synix normally. Opening Firewall requests Windows administrator approval once for a separate helper. The Control Panel and game servers keep their original permissions. Decline to monitor only, then choose **Enable changes** if you need access later.

**Back to Synix** keeps the helper available. **Firewall rules → End access** stops the helper and its optional observers. Closing Firewall or exiting Synix also ends access. A new session requires fresh approval.

**Security alerts** flags unexpected changes to Windows protection, new outbound permissions and new connections that match a monitored block. **Blocked** lists denials separately. An alert is a reason to investigate. Short connections, proxies and rules with narrower scopes can escape detection.

When Windows denies Security log access, **Show blocked apps** uses the approved session to read new outgoing block events. App names depend on Windows auditing. **Stop log reader** ends observation. Synix leaves audit settings unchanged.

Use **Firewall rules → Choose country** to review a whole-PC inbound, outbound or two-way block. The country list uses estimated IP ranges from the bundled December 2026 DB-IP data. Shared services and remote access can be affected. Updating the map leaves installed rules unchanged.

Confirm each rule change in Synix using the existing administrator approval. Use **Remove** next to a block to undo it. Rules persist when you close Synix or remove the plug-in.

## Remove

Choose **Settings → General → Synix Firewall → Remove Firewall**. Monitoring stops immediately. Restart Synix if prompted to finish removing loaded files. Windows Firewall rules, saved location preferences, the standalone app and game servers remain in place.

## Packaging

The dashboard checks the release signature against its embedded public key and restricts the package to its approved filenames. It verifies the ZIP before extraction and the installed files before loading. Incoming updates go to a separate folder under `%LOCALAPPDATA%\Synix\Plugins\firewall`. Only a normal dashboard launch can promote a pending update. The monitor and administrator helper use the active signed version.

For compatible releases, publish the Firewall project with its Folder profile. It prepares a signed `latest.json` and a ZIP named for its SHA-256 digest. Put the ZIP in site storage first, then publish the matching signed descriptor at `https://synix.info/plugins/firewall/latest.json`. The app checks this address directly. Keep older published ZIPs available to clients that still require an exact archive.

The standalone EXE has a separate public download. The plug-in installer accepts only signed releases from the Synix website. New file paths, incompatible interface changes and key replacement require a new Control Panel build.
