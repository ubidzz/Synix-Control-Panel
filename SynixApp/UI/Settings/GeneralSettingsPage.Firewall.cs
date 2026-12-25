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
        layout.Controls.Add(new Label
        {
            Text = FirewallText.Get(state switch
            {
                PluginInstallState.Installed => "Installed",
                PluginInstallState.RemovalPending => "Pending",
                PluginInstallState.Unavailable => "Unavailable",
                PluginInstallState.OtherBuild => "OtherBuild",
                _ => "InstallHelp"
            }),
            Name = "firewallStatus", AutoSize = true, Dock = DockStyle.Top,
            Font = new Font("Segoe UI", 9), Margin = new Padding(0, 0, 0, 12)
        }, 0, 1);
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

        if (state is PluginInstallState.NotInstalled or PluginInstallState.OtherBuild)
        {
            var install = AddAction("installFirewall", "Install");
            install.Click += async (_, _) => await InstallFirewallAsync(install, layout, null);
            var import = AddAction("importFirewall", "Zip");
            import.Click += async (_, _) =>
            {
                using var dialog = new OpenFileDialog { Filter = FirewallText.Get("ZipFilter"), RestoreDirectory = true };
                if (dialog.ShowDialog(this) == DialogResult.OK) await InstallFirewallAsync(import, layout, dialog.FileName);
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
        _firewallCard.Controls.Add(layout);
    }

    private async Task InstallFirewallAsync(Button button, TableLayoutPanel layout, string? archive)
    {
        if (!layout.Enabled) return;
        layout.Enabled = false;
        button.Text = FirewallText.Get("Installing");
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, EventArgs args) => cancellation.Cancel();
        Disposed += Cancel;
        try
        {
            var package = FirewallPluginLoader.Package;
            var token = cancellation.Token;
            await Task.Run(async () =>
            {
                if (archive == null) await package.InstallAsync(token);
                else
                {
                    using var stream = File.OpenRead(archive);
                    await package.InstallAsync(stream, package.DirectoryPath, token);
                }
            }, token);
            FirewallPluginLoader.NotifyInstallationChanged();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing)
                ReportFirewallError(ex, ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }
                    ? "NotPublished" : "InstallFailed");
        }
        finally
        {
            Disposed -= Cancel;
            if (!IsDisposed && !Disposing) RefreshFirewallCard(layout);
        }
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
