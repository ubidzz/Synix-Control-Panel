# Hologram mode

The Windows installer and standalone EXE include the full dashboard. Hologram mode adds a compact 3D view as an optional plug-in. Normal Minimize works independently.

## Install or remove the plug-in

1. Open **Settings → General → Hologram mode** and select **Install Hologram**.
2. Leave Settings open while Synix downloads the matching package from **synix.info**. Once verification finishes, choose folders or miniature servers.
3. Close Settings. Click the diamond beside Help or press **Ctrl+Shift+H**. You can use the installed plug-in offline.

If the site does not have a matching download yet, the full dashboard remains available. After an app update, use **Install Hologram** again if Synix needs a different build.

Select **Settings → General → Hologram mode → Remove Hologram** and confirm. Synix disables the diamond and keyboard shortcut and removes installed versions for your Windows account. If a file is in use, close and reopen Synix to finish. Settings offers **Install Hologram** again after removal. Server files, backups and preferences stay in place.

## Using the compact view

Choose a floating folder or miniature server, or use the server picker. The information card offers Start, Stop, Restart, Update, Backup, and Status. Disabled actions explain why they are unavailable. Online is shown only after Synix's readiness check succeeds; a running process alone is not sufficient.

**Restore panel**, **F12**, or closing the hologram returns to the same dashboard. Escape dismisses server details first and restores the dashboard when no server is selected. Changing views does not stop servers. Drag the SYNIX area of the title bar to move the compact window.

The options are in **Settings → General → Hologram mode**:

- Floating objects: **Folders** (the default) or **Miniature servers**. The choice is remembered and applies immediately without changing server selection or interrupting operations.
- Keep the hologram above other windows.
- Reduce motion. This explicit Synix option pauses the scene; Windows' minimize/menu animation preference does not silently freeze it.
- Use a dark compact background instead of transparency. Reopen the hologram after changing this option.
- Reset the remembered window position.

The new feature's resource catalog currently falls back to English. The existing 155 language catalogs and their availability are preserved.

Miniature servers have a beveled enclosure, three drive bays, ventilation slots, and power/activity indicators. Confirmed online servers have a steady green power light and independently blinking activity lights. Offline indicators are unlit. Reduce motion holds online indicators steadily lit. These lights are status animations, not measurements of disk or network traffic.

## Implementation

The WinForms dashboard loads the plug-in on first use. It passes the plug-in a server command interface and the saved preferences. The plug-in hosts one modeless WPF window with keyboard interop. The dashboard hides after the window renders successfully.

Folders use tabbed, extruded meshes in `Viewport3D`, with thick sides, an angled open front, inner leaves, RGB glass surfaces, and illuminated edges. A perspective camera, directional lighting, specular highlights, and a shaded core give the scene depth. The sphere has a reflective glass surface, RGB rim and bloom, and tilted arcs. Online/busy/stopped status retains a separate colored strip on each folder.

Folders keep momentum between staggered random waypoints, drifting through all three axes while gently turning and rocking. Hover holds a folder for selection; selecting it eases it forward and holds it steady while the others keep moving. The native animation clock uses the existing WinForms message loop even while the main panel is hidden. The connector and hit testing use the same perspective camera as the displayed mesh. The server picker now has a matching dark style and a visible placeholder.

The application enables per-monitor DPI awareness before creating windows. Text and geometry render at the display's pixel density, while the compact view's layout remains in DIPs. Monitor changes reapply placement using the new DPI. On tier-2 graphics hardware, WPF presents the live meshes with a higher-resolution bitmap cache; it does not synchronously read the scene back to a CPU bitmap every frame. A supersampled software render is available on lower graphics tiers. Static sphere arcs are cached and regenerated when DPI changes, and folder surfaces sharing a material are batched. The hologram uses vector shapes and live meshes rather than a fixed-resolution background image.

Server identity uses the same installation-path identity as server history and remote management. Renaming or reordering installed servers does not retarget their folders or pending commands. Action results are associated with the initiating server, even when selection changes. Duplicate identities in a damaged/imported list remain visible once with actions disabled.

`ServerPanelCommands` routes both dashboard and hologram actions through the existing Core operations. Authentication, validation, confirmations, and operation leases remain in that path. Busy status and per-server history supply progress; there is no separate server launcher or backup implementation. The compact view pauses its own rendering and refresh timers when hidden, minimized, or session-locked. Server monitoring remains in Core.

## Publishing

The EXE and MSI contain the dashboard. When the private renderer is present, publishing the Synix Control Panel project also creates a separate `Website\plugins\hologram\<build>.zip` for the Synix website.

1. Copy the contents of `Website` into the static assets of **synix.info**, keeping the filenames and folders intact. Keep older packages available for previous releases.
2. Verify that `https://synix.info/plugins/hologram/<build>.zip` returns the ZIP directly over HTTPS. The build log prints the exact URL. Redirects, sign-in pages and unrelated archives are rejected.
3. Distribute the EXE and MSI through the usual release channels. Keep plug-in ZIPs on the website only.

The ZIP filename is its SHA-256 digest. Synix embeds the expected digest and per-file hashes at build time. Keep the original ZIP unchanged. Repacking it produces a different download. Development builds can also load the verified renderer from local build output for testing.

- `Plugins/Hologram` contains the WPF window, meshes, animation, placement and selection code.
- `Synix.PluginContracts` defines the dashboard interfaces, models and text resources.
- `SynixApp/SynixEngine/Plugins` handles website downloads, installation, verification and loading for first-party plug-ins.
- `SynixApp/UI/Hologram` connects the plug-in to server commands and preferences.
- `SynixApp/Packaging/Hologram.targets` selects WPF files from the matching Windows Desktop runtime pack and embeds the expected file hashes in Synix. The loader checks them before executing the plug-in.

Keep the root `Plugins/` folder and website packages out of Git. Back up this private folder separately. A successful local publish updates `SynixApp/Packaging/Hologram.files` with only the approved checksums and filenames. Commit that file with the dashboard code. A checkout without private sources uses these checksums to verify the website download. Its tests use an in-memory package with inert data. Local builds with the renderer also run the 3D tests.

Publishing with the renderer checks installation from the generated website ZIP and renders the 3D view off-screen in a temporary folder. The dashboard has a separate startup check. The automated tests must pass before the MSI is built.

## Security and future plug-ins

Only ship reviewed Synix code. A loaded plug-in runs with the same permissions as the dashboard. The checks establish which files Synix loads. They cannot make untrusted third-party code safe.

- Give each plug-in a fixed ID, a dedicated interface and an entry point selected in the app. Keep the interface limited to the operations the plug-in needs.
- Build a separate ZIP and embed the approved archive and file hashes in Synix. Use the shared `SynixPluginPackage` and `SynixPluginLoader` for downloads and loading. A new or changed plug-in requires a matching app build.
- The only download origin is `https://synix.info`. The website cannot select the plug-in type, entry point, native libraries, install folder or trusted hashes. Synix rejects redirects and checks the download size and digest before reading the ZIP.
- Synix extracts only the names listed in the application, checks the extracted files in a temporary directory and moves the complete package into place. It rejects links and unexpected files and holds the verified DLLs open while they are in use.
- The publisher should keep the source, build machine and EXE distribution channel protected. Never load arbitrary website or third-party DLLs in the dashboard. Use an isolated process and an OS-enforced security boundary for untrusted extensions.

## Initial implementation acceptance — 2026-11-27

Environment: Windows; installed Visual Studio Professional 2026 **18.12.0** (installation **18.12.12405.243**); .NET SDK **11.0.100**.

- The baseline Debug build and updated Debug/Release builds passed.
- Twenty-three focused hologram checks passed: all six dispatch routes, stable identity, failure feedback, duplicate clicks, session lock, unavailable actions, stale results, motion bounds, hover/reduced motion, perspective projection, and placement across simulated monitor/DPI combinations. The existing embedded-form-resource check also passed after distinguishing WPF markup and the new text catalog from WinForms designer resources.
- Off-screen rendering loaded the actual XAML, folder meshes, connector, controls, and both background modes at 96, 144, 192, and 288 DPI (100%, 150%, 200%, and 300%). Alpha-zero surroundings were checked. This does not establish native desktop click-through behavior or physical monitor switching.
- The visible-text resource guard and existing settings-card rendering checks passed.
- Both explicitly authorized fixtures, Minecraft `test` and Enshrouded `testing`, passed Start, Status, Restart, Stop, Backup, and Update. Start/restart readiness and changed process identity were checked. Both servers were stopped afterward, and the original saved server list was restored byte for byte. Backup checks used a separate temporary destination. These checks exercised existing Core methods, using the existing headless option where prompts would otherwise appear; they do not substitute for clicking hologram controls and confirming dialogs.
- The updated standalone EXE passed its hidden WinForms/WPF startup check from an otherwise empty directory, using a fresh bundle-extraction cache. No separate runtime or supporting files were placed beside the EXE.
- The complete Release suite passed: **5,440 passed, 1 skipped, 0 failed** (19 minutes 20 seconds). The skipped test requires an external Satisfactory live-response fixture. Test compilation retained six existing WFO2000 warnings.
- The existing publish workflow produced the standalone EXE, MSI, and hashed release manifests. The MSI build passed without warnings/errors. Its extracted executable matched the published EXE's SHA-256 and passed the hidden WinForms/WPF startup check with a separate fresh extraction cache. This was an extracted-payload check; an interactive installed-app check remains outstanding.

## RGB and continuous-motion follow-up — 2026-11-27

The original bitmap-only animation was measured before choosing the native presentation path. On this PC, two folders took roughly 55–65 ms per synchronous software render; preparing a native frame took less than 0.1 ms on the UI thread. The latter does not measure GPU composition or establish an on-screen frame rate.

Debug verification passed 30 targeted checks, covering the existing behavior plus a native WinForms timer with no visible main form, uninterrupted drifting across multiple waypoints, changes in actual rendered pixels, reduced-motion/session-lock pauses, supersampling, and ray selection on both presentation paths. Four scaling levels and both background modes were rendered off-screen. An optional six-second animated preview uses mock servers and does not run server actions.

The updated Release build passed 44 focused checks, including those motion/rendering checks, the visible-text resource guard, and existing settings-card rendering checks. The six existing WFO2000 test-project warnings remain. The preview's 60 frames, 100 ms frame delay, and continuous-loop metadata were verified after export.

The November 27 live-server checks used the initial version of the compact view.

## Miniature-server option — 2026-11-27

Added a persisted folder/miniature-server choice to the existing Hologram settings card. Switching replaces only the scene geometry, preserving identities, positions, selection, and pending actions. Miniature servers use the existing confirmed-online flag for their power and activity lights; offline or unconfirmed servers cannot light their indicators. Reduced motion keeps online lights steady.

The Release build passed **52 focused checks**, including both visual choices, restored settings and invalid-value fallback, online/offline/reduced-motion indicators, unchanged selection/positions and hit targets at 100%, 200%, and 300% scale, existing hologram behavior, resource/settings rendering guards, and Minecraft console-stop regressions. Off-screen PNGs and an animated preview were generated from mock server data.
