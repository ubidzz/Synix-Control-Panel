// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal sealed class HologramPreferences : IHologramPreferences
{
    internal static readonly HologramPreferences Instance = new();
    private static Properties.Settings Settings => Properties.Settings.Default;

    public bool AlwaysOnTop => Settings.HologramAlwaysOnTop;
    public bool ReducedMotion => Settings.HologramReducedMotion;
    public bool DarkBackground => Settings.HologramDarkBackground;
    public HologramVisualStyle ObjectStyle => HologramAppearance.SelectedStyle;
    public string Position => Settings.HologramPosition;

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => Settings.PropertyChanged += value;
        remove => Settings.PropertyChanged -= value;
    }

    public event EventHandler? LanguageChanged
    {
        add => LocalizationManager.LanguageChanged += value;
        remove => LocalizationManager.LanguageChanged -= value;
    }

    public void SavePosition(string position)
    {
        Settings.HologramPosition = position;
        try { Settings.Save(); }
        catch (System.Configuration.ConfigurationErrorsException exception) { ApplicationLogService.WriteSuppressedException(exception); }
    }
}
