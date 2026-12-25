// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixEngine;

public partial class Core
{
	internal static string GetServerIdentity(GameServer server) => Instance.GetSafeName(
		string.IsNullOrWhiteSpace(server.ConfigurationIdentity) ? server.ServerName : server.ConfigurationIdentity);
}
