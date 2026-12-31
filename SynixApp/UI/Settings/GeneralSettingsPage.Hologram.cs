// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;
using Synix_Control_Panel.SynixApp.Design.Controls;
using Synix_Control_Panel.SynixApp.Localization;
using Synix_Control_Panel.SynixApp.UI.Hologram;

namespace Synix_Control_Panel.SynixApp.UI.Settings;

public partial class GeneralSettingsPage
{
    private ModernSettingsCard _hologramCard = null!;
    private readonly List<(Control Control, string Key)> _hologramLabels = [];
    private ModernSettingsComboBox? _hologramObjectChoice;
    private bool _updatingHologramChoices;

    private void InitializeHologramCard()
    {
        _hologramCard = new ModernSettingsCard
        {
            Name = "settingsCardHologram", AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(18)
        };
        PopulateHologramCard();
        LocalizationManager.LanguageChanged += LocalizeHologramSettings;
        Disposed += (_, _) => LocalizationManager.LanguageChanged -= LocalizeHologramSettings;
    }

    private void PopulateHologramCard()
    {
        PluginInstallState state = HologramPluginLoader.State;
        TableLayoutPanel layout = new()
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 1, RowCount = 11, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int row = 0; row < layout.RowCount; row++) layout.RowStyles.Add(new(SizeType.AutoSize));
        AddHologramLabel(layout, "Title", 0, true);
        if (state is PluginInstallState.RemovalPending or PluginInstallState.Unavailable)
        {
            AddHologramLabel(layout, state == PluginInstallState.RemovalPending ? "RemovalPending" : "PluginFolderUnavailable", 1);
            if (state == PluginInstallState.RemovalPending) AddRemoveButton(layout, 2, retry: true);
            _hologramCard.Controls.Add(layout);
            LocalizeHologramSettings(this, EventArgs.Empty);
            return;
        }
        if (state != PluginInstallState.Installed)
        {
            AddHologramLabel(layout, state == PluginInstallState.OtherBuild ? "OtherBuild" : "InstallPlugin", 1);
            ModernSettingsButton install = new()
            {
                Name = "installHologram", AutoSize = true, MinimumSize = new Size(190, 40),
                Anchor = AnchorStyles.Left, Margin = Padding.Empty
            };
            _hologramLabels.Add((install, "InstallButton"));
            install.Click += async (_, _) => await InstallHologramAsync(install, layout);
            layout.Controls.Add(install, 0, 2);
            if (state == PluginInstallState.OtherBuild) AddRemoveButton(layout, 3);
            _hologramCard.Controls.Add(layout);
            LocalizeHologramSettings(this, EventArgs.Empty);
            return;
        }
        AddHologramLabel(layout, "SettingsDescription", 1);
        AddHologramLabel(layout, "ObjectStyle", 2);
        _hologramObjectChoice = new() { Name = "hologramObjectStyle", Dock = DockStyle.Top };
        _hologramObjectChoice.DropDownStyle = ComboBoxStyle.DropDownList;
        _hologramObjectChoice.Margin = new Padding(0, 0, 0, 8);
        _hologramObjectChoice.SelectedIndexChanged += (_, _) =>
        {
            if (_updatingHologramChoices || LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;
            if (_hologramObjectChoice.SelectedItem is not LocalizedOption choice) return;
            Properties.Settings.Default.HologramObjectStyle = HologramAppearance.Parse(choice.Value).ToString();
            SaveHologramPreferences();
        };
        layout.Controls.Add(_hologramObjectChoice, 0, 3);
        AddHologramLabel(layout, "ObjectStyleHelp", 4);
        AddHologramOption(layout, "AlwaysOnTop", nameof(Properties.Settings.HologramAlwaysOnTop), 5);
        AddHologramOption(layout, "ReducedMotion", nameof(Properties.Settings.HologramReducedMotion), 6);
        AddHologramOption(layout, "DarkBackground", nameof(Properties.Settings.HologramDarkBackground), 7);
        AddHologramLabel(layout, "BackgroundHelp", 8);
        ModernSettingsButton reset = new()
        {
            Name = "hologramResetPosition", AutoSize = true, MinimumSize = new Size(160, 40),
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 0, 0)
        };
        _hologramLabels.Add((reset, "ResetPosition"));
        reset.Click += (_, _) =>
        {
            Properties.Settings.Default.HologramPosition = "";
            SaveHologramPreferences();
        };
        layout.Controls.Add(reset, 0, 9);
        AddRemoveButton(layout, 10);
        _hologramCard.Controls.Add(layout);
        LocalizeHologramSettings(this, EventArgs.Empty);
    }

    private void AddRemoveButton(TableLayoutPanel layout, int row, bool retry = false)
    {
        ModernSettingsButton remove = new()
        {
            Name = "removeHologram", AutoSize = true, MinimumSize = new Size(190, 40),
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 0, 0)
        };
        _hologramLabels.Add((remove, retry ? "RetryRemoval" : "RemoveButton"));
        remove.Click += (_, _) =>
        {
            if (!retry && LocalizedMessageBox.Show(this, HologramText.Get("ConfirmRemoval"),
                HologramText.Get("RemoveButton"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            try { HologramPluginLoader.Remove(); }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                ApplicationLogService.WriteSuppressedException(exception);
                LocalizedMessageBox.Show(this, HologramText.Get("RemovalFailed"), HologramText.Get("Title"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            RefreshHologramCard(layout);
        };
        layout.Controls.Add(remove, 0, row);
    }

    private void RefreshHologramCard(TableLayoutPanel layout)
    {
        _hologramLabels.Clear();
        _hologramObjectChoice = null;
        layout.Dispose();
        PopulateHologramCard();
        ArrangeLocalizedCards();
    }

    private async Task InstallHologramAsync(Button button, TableLayoutPanel layout)
    {
        if (!button.Enabled) return;
        layout.Enabled = false;
        button.Text = HologramText.Get("Installing");
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, EventArgs args) => cancellation.Cancel();
        Disposed += Cancel;
        try
        {
            await HologramPluginLoader.Package.InstallAsync(cancellation.Token);
            if (IsDisposed || Disposing) return;
            RefreshHologramCard(layout);
        }
        catch (Exception exception)
        {
            if (IsDisposed || Disposing) return;
            ApplicationLogService.WriteSuppressedException(exception);
            layout.Enabled = true;
            button.Text = HologramText.Get("InstallButton");
            string key = exception is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }
                ? "NotPublished" : "InstallFailed";
            LocalizedMessageBox.Show(this, HologramText.Get(key), HologramText.Get("Title"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { Disposed -= Cancel; }
    }

    private void AddHologramLabel(TableLayoutPanel layout, string key, int row, bool heading = false)
    {
        Label label = new()
        {
            AutoSize = true, Dock = DockStyle.Top, UseMnemonic = false,
            Margin = new Padding(0, 0, 0, heading ? 8 : 12),
            Font = new Font("Segoe UI", heading ? 11 : 9, heading ? FontStyle.Bold : FontStyle.Regular)
        };
        _hologramLabels.Add((label, key));
        layout.Controls.Add(label, 0, row);
    }

    private void AddHologramOption(TableLayoutPanel layout, string key, string setting, int row)
    {
        CheckBox option = new()
        {
            Name = setting, AutoSize = true, Dock = DockStyle.Top,
            Margin = new Padding(0, 2, 0, 10), UseVisualStyleBackColor = true,
            Checked = (bool)Properties.Settings.Default[setting]
        };
        _hologramLabels.Add((option, key));
        option.CheckedChanged += (_, _) =>
        {
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;
            Properties.Settings.Default[setting] = option.Checked;
            SaveHologramPreferences();
        };
        layout.Controls.Add(option, 0, row);
    }

    private void LocalizeHologramSettings(object? sender, EventArgs e)
    {
        foreach (var (control, key) in _hologramLabels)
        {
            control.Text = HologramText.Get(key);
            control.AccessibleName = control.Text;
        }
        if (_hologramObjectChoice is null || _hologramObjectChoice.IsDisposed) return;
        _updatingHologramChoices = true;
        _hologramObjectChoice.BeginUpdate();
        try
        {
            _hologramObjectChoice.AccessibleName = HologramText.Get("ObjectStyle");
            _hologramObjectChoice.Items.Clear();
            _hologramObjectChoice.Items.AddRange([
                LocalizedOption.FromDisplayText(nameof(HologramVisualStyle.Folders), HologramText.Get("ObjectFolders")),
                LocalizedOption.FromDisplayText(nameof(HologramVisualStyle.MiniServers), HologramText.Get("ObjectMiniServers"))]);
            SelectOption(_hologramObjectChoice, HologramAppearance.SelectedStyle.ToString());
            _hologramObjectChoice.FitDropDownToItems();
        }
        finally { _hologramObjectChoice.EndUpdate(); _updatingHologramChoices = false; }
    }

    private static void SaveHologramPreferences()
    {
        try { Properties.Settings.Default.Save(); }
        catch (System.Configuration.ConfigurationErrorsException exception) { ApplicationLogService.WriteSuppressedException(exception); }
    }
}
