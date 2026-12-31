// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.Design.Controls;
using Synix_Control_Panel.SynixApp.UI.Firewall;
using System.Runtime.InteropServices;

namespace Synix_Control_Panel.SynixApp.UI.Dashboard;

public partial class MainGUI
{
    private Button? _firewallButton;
    private readonly FirewallInstance _firewallInstance = new();
    private System.Windows.Forms.Timer? _standaloneWatch;
    private FirewallSession? _firewallSession;
    private bool _firewallReady;
    private bool _firewallExited;
    private Task<IFirewallPlugin>? _firewallLoading;
    private readonly CancellationTokenSource _firewallChecks = new();
    private NotifyIcon? _firewallTray;

    private async void InitializeFirewallMode(object? sender, EventArgs e)
    {
        Shown -= InitializeFirewallMode;
        var token = _firewallChecks.Token;
        try
        {
            // Only the plug-in depends on pending package verification. Let the
            // dashboard paint and handle server actions while it runs.
            await FirewallPluginLoader.PrepareAsync(token);
            if (token.IsCancellationRequested || IsDisposed || Disposing) return;
            FirewallPluginLoader.InstallationChanged += RefreshFirewallMode;
            _firewallReady = true;
            RefreshFirewallMode();
            CheckFirewallUpdates();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            ApplicationLogService.WriteSuppressedException(exception);
        }
    }

    private void CheckFirewallUpdates()
    {
#if SYNIX_STABLE_RELEASE
        if (_firewallReady && !IsDisposed && !Disposing)
            _ = FirewallPluginLoader.CheckAsync(install: false, _firewallChecks.Token);
#endif
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool DestroyIcon(IntPtr icon);

    private bool CanOpenFirewallFromTray =>
        !IsDisposed && !Disposing && Enabled && _hologram == null && _firewallSession?.Active != true;

    private ContextMenuStrip CreateFirewallTrayMenu()
    {
        var menu = new ContextMenuStrip();
        var open = menu.Items.Add(FirewallText.Get("TrayOpen"), null, (_, _) =>
        {
            if (CanOpenFirewallFromTray) ShowFirewall();
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(FirewallText.Get("TrayExit"), null, (_, _) => ExitFirewallFromTray());
        SynixMenuStyler.Apply(menu);
        menu.Opening += (_, _) => open.Enabled = CanOpenFirewallFromTray;
        return menu;
    }

    private void ExitFirewallFromTray()
    {
        if (IsDisposed || Disposing || _firewallSession?.Active == true) return;
        // Keep the installed button available, but don't restart on a Settings refresh.
        _firewallExited = true;
        ReleaseFirewallMonitor();
        SetFirewallStatus(FirewallText.Get("MonitorStopped"), "");
    }

    private void CreateFirewallTray()
    {
        if (_firewallTray != null || _firewallButton?.Image is not Bitmap image) return;
        IntPtr handle = image.GetHicon();
        try
        {
            _firewallTray = new NotifyIcon
            {
                Icon = (Icon)Icon.FromHandle(handle).Clone(),
                Text = FirewallText.Get("Title"),
                ContextMenuStrip = CreateFirewallTrayMenu(),
                Visible = true
            };
            _firewallTray.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left && CanOpenFirewallFromTray)
                    ShowFirewall();
            };
        }
        finally { DestroyIcon(handle); }
    }

    private void RefreshFirewallMode()
    {
        if (IsDisposed || Disposing) return;
        if (!FirewallPluginLoader.IsInstalled)
        {
            DisposeFirewallMode();
            return;
        }

        if (_firewallButton == null)
        {
            _firewallButton = new SynixButton
            {
                Name = "btnFirewall",
                Text = FirewallText.Get("Button"),
                AccessibleName = FirewallText.Get("Title"),
                Image = Properties.Resources.firewall_icon,
                Font = btnAddServer.Font,
                FillColor = SettingsPalette.InfoSurface,
                FillColorSecondary = SettingsPalette.Selection,
                BorderColor = SettingsPalette.AccentSoft,
                BorderRadius = 10,
                Size = new Size(btnHelp.Width * 3, btnHelp.Height),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                TabIndex = btnHelp.TabIndex
            };
            _firewallButton.Click += (_, _) => ShowFirewall();
            titleBar.Controls.Add(_firewallButton);
            ThemeManager.Apply(_firewallButton);
            toolTip1.SetToolTip(_firewallButton, FirewallText.Get("Title") + " (Ctrl+Shift+F)");
        }
        _firewallButton.Location = new Point((_hologramButton ?? btnHelp).Left - _firewallButton.Width - 6, btnHelp.Top);
        if (_firewallReady && _firewallSession == null && _firewallLoading == null)
            StartFirewall(open: false);
    }

    private void ShowFirewall() => StartFirewall(open: true);

    private void WaitForStandaloneExit()
    {
        if (_standaloneWatch != null) return;
        SetFirewallStatus(FirewallText.Get("Standalone"), "");
        _standaloneWatch = new System.Windows.Forms.Timer { Interval = 2000 };
        _standaloneWatch.Tick += (_, _) => StartFirewall(open: false);
        _standaloneWatch.Start();
    }

    private void StopStandaloneWatch()
    {
        _standaloneWatch?.Dispose();
        _standaloneWatch = null;
    }

    private async void StartFirewall(bool open)
    {
        var button = _firewallButton;
        if (button == null || IsDisposed || Disposing || (open && _hologram != null)) return;
        if (open) _firewallExited = false;
        else if (_firewallExited) return;
        Task<IFirewallPlugin>? loading = null;
        try
        {
            if (_firewallSession == null)
            {
                if (!_firewallInstance.TryAcquire(showStandalone: open))
                {
                    WaitForStandaloneExit();
                    return;
                }
                StopStandaloneWatch();
                if (!FirewallPluginLoader.IsInstalled)
                {
                    DisposeFirewallMode();
                    return;
                }
                CreateFirewallTray();
                ReportFirewallStatus(FirewallMonitorState.Starting, 0);
                // A click during package verification joins the same load.
                loading = _firewallLoading ??= Task.Run(() => FirewallPluginLoader.Instance);
                var plugin = await loading;
                if (IsDisposed || Disposing || button != _firewallButton || loading != _firewallLoading) return;
                if (!FirewallPluginLoader.IsInstalled)
                {
                    DisposeFirewallMode();
                    return;
                }
                _firewallSession ??= new FirewallSession(plugin.Create, handle =>
                {
                    _fullPanelState = WindowState;
                    ApplicationUiService.SetCompactDialogOwner(new CompactWindowOwner(handle));
                    if (_firewallTray != null) _firewallTray.Visible = false;
                    Hide();
                }, RestoreFromFirewall, ReportFirewallStatus);
            }
            if (open && _hologram == null) _firewallSession.Open();
            else _firewallSession.StartBackground();
        }
        catch (Exception exception)
        {
            ApplicationLogService.WriteSuppressedException(exception);
            if (IsDisposed || Disposing || button != _firewallButton ||
                (loading != null && loading != _firewallLoading)) return;
            ReleaseFirewallMonitor();
            ReportFirewallStatus(FirewallMonitorState.Unavailable, 0);
            if (open)
                LocalizedMessageBox.Show(this, FirewallText.Get("OpenFailed"), FirewallText.Get("Title"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ReportFirewallStatus(FirewallMonitorState state, int unread)
    {
        if (_firewallButton == null || IsDisposed || Disposing) return;
        string status = FirewallText.Get("Monitor" + state);
        if (unread > 0) status += " " + string.Format(FirewallText.Get("Unread"), unread);
        string indicator = state switch
        {
            FirewallMonitorState.Unavailable => " !",
            _ when unread > 0 => " !",
            FirewallMonitorState.Paused => " Ⅱ",
            FirewallMonitorState.Live => " ●",
            _ => ""
        };
        SetFirewallStatus(status, indicator);
    }

    private void SetFirewallStatus(string status, string indicator)
    {
        if (_firewallButton == null || IsDisposed || Disposing) return;
        _firewallButton.Text = FirewallText.Get("Button") + indicator;
        _firewallButton.AccessibleDescription = status;
        if (_firewallTray != null)
        {
            string tip = FirewallText.Get("Title") + " · " + status;
            _firewallTray.Text = tip.Length > 127 ? tip[..127] : tip;
        }
        toolTip1.SetToolTip(_firewallButton, FirewallText.Get("Title") + " (Ctrl+Shift+F)" + Environment.NewLine + status);
    }

    private void RestoreFromFirewall()
    {
        ApplicationUiService.SetCompactDialogOwner(null);
        if (IsDisposed || Disposing) return;
        if (_firewallTray != null) _firewallTray.Visible = true;
        Show();
        WindowState = _fullPanelState == FormWindowState.Minimized ? FormWindowState.Normal : _fullPanelState;
        Activate();
    }

    private void ReleaseFirewallMonitor()
    {
        StopStandaloneWatch();
        _firewallLoading = null;
        var session = _firewallSession;
        _firewallSession = null;
        try { session?.Dispose(); }
        catch (Exception exception) { ApplicationLogService.WriteSuppressedException(exception); }
        finally
        {
            _firewallInstance.Dispose();
            if (_firewallTray != null)
            {
                _firewallTray.Visible = false;
                var icon = _firewallTray.Icon;
                var menu = _firewallTray.ContextMenuStrip;
                _firewallTray.Dispose();
                _firewallTray = null;
                menu?.Dispose();
                icon?.Dispose();
            }
        }
    }

    private void DisposeFirewallMode()
    {
        _firewallExited = false;
        ReleaseFirewallMonitor();
        if (_firewallButton == null) return;
        toolTip1.SetToolTip(_firewallButton, null);
        _firewallButton.Dispose();
        _firewallButton = null;
    }
}
