// ============================================================================
// PROJECT: Synix Game Server Control Panel
// AUTHOR: Jason Turner (ubidzz)
// COPYRIGHT: © 2026 All Rights Reserved.
//
// LEGAL NOTICE:
// This source code is proprietary and confidential.
// 1. Permission is granted for PERSONAL, NON-COMMERCIAL use only.
// 2. You may modify this code for your own use, but you may NOT redistribute,
//    rebrand, or sell this code or derivative works without written consent.
// 3. The "Synix" brand and logic remain the property of Jason Turner.
// ============================================================================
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

