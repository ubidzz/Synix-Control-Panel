// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.UI.Configuration
{
	internal sealed record ConfigurationEditorFile(string Path, ConfigFormat Format, bool AllowTextEditing = false);
}
