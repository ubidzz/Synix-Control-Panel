# Synix Firewall plug-in

Synix Firewall is an optional Windows connection monitor. It opens inside the running Synix Control Panel process. Switching views keeps your servers, dashboard selection and ongoing jobs in place.

## Install

1. Open **Settings → General → Synix Firewall**.
2. Choose **Install Firewall**. Synix looks for the package supplied with the build, then checks synix.info if needed. Keep Settings open until installation finishes.
3. If you have the matching package separately, choose **Install from ZIP** and select the original ZIP without extracting or editing it.
4. Monitoring starts as soon as installation finishes and each time you launch Synix. To see activity, close Settings and choose **Firewall** on the dashboard or press **Ctrl+Shift+F**.

An installed plug-in works offline. A new Synix release may require a different package. If a package fails verification, use the matching ZIP from that release. The standalone SynixFirewall.exe is independent of this installation.

## Switch views

- Hover over **Firewall** to check its status. **●** means monitoring is live, **Ⅱ** means it is paused, and **!** means there are unread security alerts or the monitor is unavailable.
- **Firewall** hides the dashboard once the monitor has rendered. The dashboard stays available if opening fails.
- **Back to Synix** returns to your dashboard. The monitor keeps its current page, history, watchlist and pause state. Live sampling continues in the background unless paused.
- **Pause** suspends sampling. Select **Resume** to restart it.
- **Close (X)** on Firewall returns to the dashboard and ends administrator access. Regular monitoring continues with the same activity history. To end it, exit Synix or remove the plug-in.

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

The dashboard stores the approved package digest and file hashes. It verifies the ZIP before extraction and the installed files before loading. Only the matched plug-in build can be used. The per-user installation is under `%LOCALAPPDATA%\Synix\Plugins\firewall`.

When the separate plug-in project is present, publishing Synix generates `Website\plugins\firewall\<sha256>.zip` beside the EXE and MSI. Keep this package with the release. For online installation, the unchanged archive needs to be available at the same relative path under the site root, starting with `plugins/`. A source checkout without the plug-in project uses the packaged file list in `SynixApp\Packaging\Firewall.files`.
