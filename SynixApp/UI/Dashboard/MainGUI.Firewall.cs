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

    private void RefreshFirewallMode()
    {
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
    }

    private void ShowFirewall()
    {
        if (_hologram != null || _firewallSession?.Active == true || IsDisposed || Disposing) return;
        try
        {
            _firewallSession ??= new FirewallSession(() => FirewallPluginLoader.Instance.Create(), handle =>
            {
                _fullPanelState = WindowState;
                ApplicationUiService.SetCompactDialogOwner(new CompactWindowOwner(handle));
                Hide();
            }, RestoreFromFirewall);
            _firewallSession.Open();
        }
        catch (Exception exception)
        {
            ApplicationLogService.WriteSuppressedException(exception);
            if (!IsDisposed && !Disposing)
                LocalizedMessageBox.Show(this, FirewallText.Get("OpenFailed"), FirewallText.Get("Title"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
        _firewallSession?.Dispose();
        _firewallSession = null;
        if (_firewallButton == null) return;
        toolTip1.SetToolTip(_firewallButton, null);
        _firewallButton.Dispose();
        _firewallButton = null;
    }
}
