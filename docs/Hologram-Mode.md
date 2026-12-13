# Hologram mode

Hologram mode is an optional compact view of the existing control panel. Open it with the diamond button beside Help in the dashboard title bar, or **Ctrl+Shift+H**. Normal Minimize continues to work independently.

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

The existing WinForms entry point, message loop, solution format, and .NET 11 target remain in use. The same UI project enables WPF and hosts one modeless `HologramWindow`, with `ElementHost.EnableModelessKeyboardInterop` for keyboard input. The dashboard is hidden only after the window renders successfully.

Folders use tabbed, extruded meshes in `Viewport3D`, with thick sides, an angled open front, inner leaves, RGB glass surfaces, and illuminated edges. A perspective camera, directional lighting, specular highlights, and a shaded core give the scene depth. The sphere has a reflective glass surface, RGB rim and bloom, and tilted arcs. Online/busy/stopped status retains a separate colored strip on each folder.

Folders keep momentum between staggered random waypoints, drifting through all three axes while gently turning and rocking. Hover holds a folder for selection; selecting it eases it forward and holds it steady while the others keep moving. The native animation clock uses the existing WinForms message loop even while the main panel is hidden. The connector and hit testing use the same perspective camera as the displayed mesh. The server picker now has a matching dark style and a visible placeholder.

The application enables per-monitor DPI awareness before creating windows. Text and geometry render at the display's pixel density, while the compact view's layout remains in DIPs. Monitor changes reapply placement using the new DPI. On tier-2 graphics hardware, WPF presents the live meshes with a higher-resolution bitmap cache; it does not synchronously read the scene back to a CPU bitmap every frame. A supersampled software render is available on lower graphics tiers. Static sphere arcs are cached and regenerated when DPI changes, and folder surfaces sharing a material are batched. The hologram uses vector shapes and live meshes rather than a fixed-resolution background image.

Server identity uses the same installation-path identity as server history and remote management. Renaming or reordering installed servers does not retarget their folders or pending commands. Action results are associated with the initiating server, even when selection changes. Duplicate identities in a damaged/imported list remain visible once with actions disabled.

`ServerPanelCommands` routes both dashboard and hologram actions through the existing Core operations. Authentication, validation, confirmations, and operation leases remain in that path. Busy status and per-server history supply progress; there is no separate server launcher or backup implementation. The compact view pauses its own rendering and refresh timers when hidden, minimized, or session-locked. Server monitoring remains in Core.

Publishing still produces the single executable used by the existing MSI. WPF's mixed-mode graphics dependencies are bundled for extraction on launch. The publish smoke check now loads and lays out the WPF view without displaying a window or loading live servers.

Changed areas:

- `SynixApp/UI/Hologram/`: window, scene meshes, perspective projection, motion, placement, shared commands, selection/session model, and feature text resources.
- `SynixApp/UI/Dashboard/MainGUI.Hologram.cs` and `MainGUI.cs`: compact-view entry/restore and shared action routing.
- `SynixApp/UI/Settings/GeneralSettingsPage.Hologram.cs`, existing settings layout, and `SynixApp/Properties/Settings.*`: persisted options in the existing settings window.
- `SynixApp/Program.cs`, the app project, `ApplicationUiService.cs`, and `LocalizedMessageBox.cs`: DPI, WPF packaging/startup checks, and confirmation-dialog ownership.
- `SynixApp/Tests/UI/HologramTests.cs` and `UserInterfaceResourceTests.cs`: compact-view regression coverage and WPF resource classification.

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

## v1.0.28 publish verification — 2026-12-12

The Visual Studio 2026 Release publish included both visual styles and continuous motion. The standalone EXE passed its hidden startup check. The full suite recorded **5,636 passes, 1 skip and 0 failures**. The optional Satisfactory check requires a live server. The EXE and MSI matched the SHA-256 hashes in both release manifests.

Manual checks still include opening both designers and using F5 in Visual Studio, switching between the dashboard and hologram, confirming actions, clicking through transparent areas, moving between physical displays with different scaling, locking the session, and launching Synix after an MSI installation.
