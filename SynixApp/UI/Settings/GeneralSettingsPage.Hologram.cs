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
    private readonly ModernSettingsComboBox _hologramObjectChoice = new() { Name = "hologramObjectStyle" };
    private bool _updatingHologramChoices;

    private void InitializeHologramCard()
    {
        _hologramCard = new ModernSettingsCard
        {
            Name = "settingsCardHologram", AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(18)
        };
        TableLayoutPanel layout = new()
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 1, RowCount = 10, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int row = 0; row < 10; row++) layout.RowStyles.Add(new(SizeType.AutoSize));
        AddHologramLabel(layout, "Title", 0, true);
        AddHologramLabel(layout, "SettingsDescription", 1);
        AddHologramLabel(layout, "ObjectStyle", 2);
        _hologramObjectChoice.Dock = DockStyle.Top;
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
        _hologramCard.Controls.Add(layout);
        LocalizationManager.LanguageChanged += LocalizeHologramSettings;
        Disposed += (_, _) => LocalizationManager.LanguageChanged -= LocalizeHologramSettings;
        LocalizeHologramSettings(this, EventArgs.Empty);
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
