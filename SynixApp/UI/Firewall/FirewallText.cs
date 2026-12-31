// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Globalization;
using System.Resources;

namespace Synix_Control_Panel.SynixApp.UI.Firewall;

internal static class FirewallText
{
    // Feature resources fall back independently, so adding this optional view does
    // not remove any of the existing complete language catalogs from the picker.
    private static readonly ResourceManager Resources = new(typeof(FirewallText));
    internal static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
