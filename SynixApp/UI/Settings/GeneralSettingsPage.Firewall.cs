// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design.Controls;
using Synix_Control_Panel.SynixApp.UI.Firewall;

namespace Synix_Control_Panel.SynixApp.UI.Settings;

public partial class GeneralSettingsPage
{
    private readonly ModernSettingsCard _firewallCard = new()
    {
        Name = "settingsCardFirewall", AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(18)
    };

    private void InitializeFirewallCard()
    {
        PluginInstallState state = FirewallPluginLoader.State;
        var layout = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 1, RowCount = 3, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < layout.RowCount; i++) layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Text = FirewallText.Get("Title"), AutoSize = true, Dock = DockStyle.Top,
            Font = new Font("Segoe UI", 11, FontStyle.Bold), Margin = new Padding(0, 0, 0, 8)
        }, 0, 0);
        var status = new Label
        {
            Name = "firewallStatus", AutoSize = true, Dock = DockStyle.Top,
            Font = new Font("Segoe UI", 9), Margin = new Padding(0, 0, 0, 12)
        };
        layout.Controls.Add(status, 0, 1);
        var actions = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            Margin = Padding.Empty, WrapContents = true
        };
        layout.Controls.Add(actions, 0, 2);
        ModernSettingsButton AddAction(string name, string caption)
        {
            var button = new ModernSettingsButton
            {
                Name = name, AutoSize = true, MinimumSize = new Size(166, 40),
                Text = FirewallText.Get(caption), Margin = new Padding(0, 0, 8, 4)
            };
            actions.Controls.Add(button);
            return button;
        }

        if (state is PluginInstallState.NotInstalled or PluginInstallState.OtherBuild or PluginInstallState.Installed)
        {
            bool installed = state == PluginInstallState.Installed;
            var check = installed ? AddAction("checkFirewallUpdates", "CheckUpdates") : AddAction("installFirewall", "Install");
            check.Click += async (_, _) =>
            {
                using var cancellation = new CancellationTokenSource();
                void Cancel(object? sender, EventArgs args) => cancellation.Cancel();
                Disposed += Cancel;
                try { await FirewallPluginLoader.CheckAsync(!installed, cancellation.Token); }
                finally { Disposed -= Cancel; }
            };
        }
        if (state is PluginInstallState.Installed or PluginInstallState.OtherBuild or PluginInstallState.RemovalPending)
        {
            bool retry = state == PluginInstallState.RemovalPending;
            var remove = AddAction("removeFirewall", retry ? "Retry" : "Remove");
            remove.Click += (_, _) =>
            {
                if (!retry && LocalizedMessageBox.Show(this, FirewallText.Get("Confirm"), FirewallText.Get("Title"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try { FirewallPluginLoader.Remove(); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    ReportFirewallError(ex, "RemovalFailed");
                }
                FirewallPluginLoader.NotifyInstallationChanged();
                RefreshFirewallCard(layout);
            };
        }
        void UpdateStatus()
        {
            if (IsDisposed || Disposing || layout.IsDisposed) return;
            if (!FirewallPluginLoader.Checking && state != FirewallPluginLoader.State)
            {
                RefreshFirewallCard(layout);
                return;
            }

            bool installed = state == PluginInstallState.Installed;
            actions.Enabled = !FirewallPluginLoader.Checking;
            string caption = state switch
            {
                PluginInstallState.Preparing => FirewallText.Get("Preparing"),
                PluginInstallState.Installed => string.Format(FirewallText.Get("Installed"), FirewallPluginLoader.Version),
                PluginInstallState.RemovalPending => FirewallText.Get("Pending"),
                PluginInstallState.Unavailable => FirewallText.Get("Unavailable"),
                PluginInstallState.OtherBuild => FirewallText.Get("OtherBuild"),
                _ => FirewallText.Get("InstallHelp")
            };
            string update = state == PluginInstallState.Preparing ? ""
                : FirewallPluginLoader.Checking ? FirewallText.Get(installed ? "Checking" : "Installing")
                : FirewallPluginLoader.PendingVersion is Version pending ? string.Format(FirewallText.Get("Restart"), pending)
                : FirewallPluginLoader.Result switch
                {
                    FirewallUpdateResult.Current => FirewallText.Get("Current"),
                    FirewallUpdateResult.Failed => FirewallText.Get(installed ? "CheckFailed" : "InstallFailed"),
                    _ => ""
                };
            status.Text = update.Length == 0 ? caption : caption + Environment.NewLine + update;
        }
        FirewallPluginLoader.UpdateChanged += UpdateStatus;
        layout.Disposed += (_, _) => FirewallPluginLoader.UpdateChanged -= UpdateStatus;
        _firewallCard.Controls.Add(layout);
        UpdateStatus();
    }

    private void ReportFirewallError(Exception exception, string key)
    {
        ApplicationLogService.WriteSuppressedException(exception);
        LocalizedMessageBox.Show(this, FirewallText.Get(key), FirewallText.Get("Title"),
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void RefreshFirewallCard(TableLayoutPanel layout)
    {
        layout.Dispose();
        InitializeFirewallCard();
        ArrangeLocalizedCards();
    }
}
