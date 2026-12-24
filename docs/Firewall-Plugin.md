# Synix Firewall plug-in

Synix Firewall is an optional Windows connection monitor. It opens inside the running Synix Control Panel process. Switching views keeps your servers, dashboard selection and ongoing jobs in place.

## Install

1. Open **Settings → General → Synix Firewall**.
2. Choose **Install Firewall**. Synix looks for the package supplied with the build, then checks synix.info if needed. Keep Settings open until installation finishes.
3. If you have the matching package separately, choose **Install from ZIP** and select the original ZIP without extracting or editing it.
4. Close Settings. Click **Firewall** on the dashboard title bar or press **Ctrl+Shift+F**.

An installed plug-in works offline. A new Synix release may require a different package. If a package fails verification, use the matching ZIP from that release. The standalone SynixFirewall.exe is independent of this installation.

## Switch views

- **Firewall** hides the dashboard once the monitor has rendered. The dashboard stays available if opening fails.
- **Back to Synix** returns to your dashboard. The monitor keeps its current page, history, watchlist and pause state. Live sampling continues in the background unless paused.
- **Pause** suspends sampling. Select **Resume** to restart it.
- **Close (X)** on the firewall ends the monitoring session and restores the dashboard. Closing Synix also ends a hidden session.

## Monitoring and privacy

The monitor reads Windows connection tables and counters. **Active UDP** shows traffic rates by default. **Enable UDP details** requests Windows approval for a temporary observer that identifies recent UDP peers. Choose **Stop UDP details** or close the firewall to stop the observer. Monitoring alone makes no changes to Windows Firewall rules.

The plug-in shares the standalone firewall's location preferences and IP database. Automatic marker detection contacts ipify to find your public IP. Locations are looked up locally. To choose the marker yourself, open **Settings** inside the firewall and use the manual city option.

## Remove

Choose **Settings → General → Synix Firewall → Remove Firewall**. If the plug-in was opened this session, restart Synix to finish removing loaded files. Windows Firewall rules, saved location preferences, the standalone app and game servers remain in place.

## Packaging

The dashboard stores the approved package digest and file hashes. It verifies the ZIP before extraction and the installed files before loading. Only the matched plug-in build can be used. The per-user installation is under `%LOCALAPPDATA%\Synix\Plugins\firewall`.

When the separate plug-in project is present, publishing Synix generates `Website\plugins\firewall\<sha256>.zip` beside the EXE and MSI. Keep this package with the release. For online installation, the unchanged archive needs to be available at the same relative path under the site root, starting with `plugins/`. A source checkout without the plug-in project uses the packaged file list in `SynixApp\Packaging\Firewall.files`.
