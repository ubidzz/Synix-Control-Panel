// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixEngine
{
	public static class ServerIconCache
	{
		public static Dictionary<string, Image> Icons { get; } =
			new(StringComparer.OrdinalIgnoreCase);
	}
}
