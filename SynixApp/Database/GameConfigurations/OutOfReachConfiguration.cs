// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class OutOfReachConfiguration : ConfigurationDefinition
	{
		// SmartFox ships the complete XML with separate TCP and UDP bindings.
		// Leave those bindings and all other settings under the server's control.
		public override string GameName => "Out of Reach";
		public override string RelativePath => @"SFS2X\config\server.xml";
		public override ConfigFormat Format => ConfigFormat.XML;
	}
}

