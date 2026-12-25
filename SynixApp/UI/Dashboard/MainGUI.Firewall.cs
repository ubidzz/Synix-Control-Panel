// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.Design.Controls;
using Synix_Control_Panel.SynixApp.UI.Firewall;

namespace Synix_Control_Panel.SynixApp.UI.Dashboard;

public partial class MainGUI
{
    private Button? _firewallButton;
    private FirewallSession? _firewallSession;
    private bool _firewallReady;
    private Task<IFirewallPlugin>? _firewallLoading;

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

    private async void StartFirewall(bool open)
    {
        var button = _firewallButton;
        if (button == null || IsDisposed || Disposing || (open && _hologram != null)) return;
        try
        {
            // Verify the installed package off the UI thread. A click during startup joins the same load.
            if (_firewallSession == null)
            {
                ReportFirewallStatus(FirewallMonitorState.Starting, 0);
                var plugin = await (_firewallLoading ??= Task.Run(() => FirewallPluginLoader.Instance));
                if (IsDisposed || Disposing || button != _firewallButton || !FirewallPluginLoader.IsInstalled) return;
                _firewallSession ??= new FirewallSession(plugin.Create, handle =>
                {
                    _fullPanelState = WindowState;
                    ApplicationUiService.SetCompactDialogOwner(new CompactWindowOwner(handle));
                    Hide();
                }, RestoreFromFirewall, ReportFirewallStatus);
            }
            if (open && _hologram == null) _firewallSession.Open();
            else _firewallSession.StartBackground();
        }
        catch (Exception exception)
        {
            ApplicationLogService.WriteSuppressedException(exception);
            if (IsDisposed || Disposing || button != _firewallButton) return;
            _firewallLoading = null;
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
        _firewallButton.Text = FirewallText.Get("Button") + indicator;
        _firewallButton.AccessibleDescription = status;
        toolTip1.SetToolTip(_firewallButton, FirewallText.Get("Title") + " (Ctrl+Shift+F)" + Environment.NewLine + status);
    }

    private void RestoreFromFirewall()
    {
        ApplicationUiService.SetCompactDialogOwner(null);
        if (IsDisposed || Disposing) return;
        Show();
        WindowState = _fullPanelState == FormWindowState.Minimized ? FormWindowState.Normal : _fullPanelState;
        Activate();
    }

    private void DisposeFirewallMode()
    {
        _firewallLoading = null;
        _firewallSession?.Dispose();
        _firewallSession = null;
        if (_firewallButton == null) return;
        toolTip1.SetToolTip(_firewallButton, null);
        _firewallButton.Dispose();
        _firewallButton = null;
    }
}
