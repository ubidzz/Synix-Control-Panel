// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Globalization;
using System.Resources;

namespace Synix_Control_Panel.SynixEngine;

internal static class PluginErrors
{
    private static readonly ResourceManager Resources = new(typeof(PluginErrors));

    internal static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
    internal static string Format(string key, string file) => string.Format(CultureInfo.CurrentUICulture, Get(key), file);
}
