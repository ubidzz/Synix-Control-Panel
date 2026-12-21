// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal enum HologramVisualStyle { Folders, MiniServers }

internal static class HologramAppearance
{
    internal static HologramVisualStyle SelectedStyle => Parse(Properties.Settings.Default.HologramObjectStyle);
    internal static HologramVisualStyle Parse(string? value) =>
        string.Equals(value, nameof(HologramVisualStyle.MiniServers), StringComparison.OrdinalIgnoreCase)
            ? HologramVisualStyle.MiniServers : HologramVisualStyle.Folders;
}
