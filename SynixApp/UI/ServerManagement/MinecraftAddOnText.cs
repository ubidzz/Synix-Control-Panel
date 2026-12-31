// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Globalization;
using System.Resources;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal static class MinecraftAddOnText
{
	private static readonly ResourceManager Resources = new(typeof(MinecraftAddOnText));
	internal static string Get(string key, params object[] args)
	{
		string value = Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
		return args.Length == 0 ? value : string.Format(CultureInfo.CurrentCulture, value, args);
	}
}
