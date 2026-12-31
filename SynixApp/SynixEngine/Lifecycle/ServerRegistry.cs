// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;

namespace Synix_Control_Panel.SynixEngine
{
	public static class ServerRegistry
	{
		public static BindingList<GameServer> Servers { get; } = [];

		public static List<GameServer> Snapshot()
		{
			return Servers.ToList();
		}
	}
}
