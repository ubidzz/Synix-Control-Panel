namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal enum HologramVisualStyle { Folders, MiniServers }

internal static class HologramAppearance
{
    internal static HologramVisualStyle SelectedStyle => Parse(Properties.Settings.Default.HologramObjectStyle);
    internal static HologramVisualStyle Parse(string? value) =>
        string.Equals(value, nameof(HologramVisualStyle.MiniServers), StringComparison.OrdinalIgnoreCase)
            ? HologramVisualStyle.MiniServers : HologramVisualStyle.Folders;
}
