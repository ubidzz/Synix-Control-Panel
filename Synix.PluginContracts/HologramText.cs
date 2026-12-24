// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Globalization;
using System.Resources;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal static class HologramText
{
    // Feature resources fall back independently, so adding this optional view does
    // not remove any of the existing complete language catalogs from the picker.
    private static readonly ResourceManager Resources = new(
        "Synix_Control_Panel.UI.Hologram.HologramStrings", typeof(HologramText).Assembly);
    internal static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
    internal static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentUICulture, Get(key), args);
}
