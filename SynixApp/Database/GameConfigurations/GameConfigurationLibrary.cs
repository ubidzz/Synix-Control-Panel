// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database.GameDefinitions;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations;

// The resource provides the example. Editing always opens the selected server's own file.
internal static class GameConfigurationLibrary
{
	private static readonly string[] DefaultResources = typeof(GameConfigurationLibrary).Assembly
		.GetManifestResourceNames().Where(n => n.Contains(".Defaults.", StringComparison.Ordinal)).ToArray();

	private static IEnumerable<(string Name, string Resource)> Defaults(string game)
	{
		if (!TrustedGameDefinitionCatalog.TryGetPackage(game, out var package) || package == null)
			yield break;
		string manifest = $"{package.Definition.DefinitionId}.game.json";
		string prefix = package.ResourceName[..^manifest.Length] + "Defaults.";
		foreach (string resource in DefaultResources)
			if (resource.StartsWith(prefix, StringComparison.Ordinal))
				yield return (resource[prefix.Length..], resource);
	}

	// Generated Unreal settings sometimes live outside the primary configuration directory.
	// Only resolve reviewed filenames, never search other installations or the capture folder.
	internal static IEnumerable<(string Path, ConfigFormat Format)> EditorPaths(GameServer server)
	{
		var game = GameDatabase.GetGame(server.Game);
		if (game == null || string.IsNullOrWhiteSpace(game.RelativeConfigPath) ||
			string.IsNullOrWhiteSpace(server.InstallPath))
			yield break;

		foreach (var (name, _) in Defaults(game.Game))
		{
			string primary = game.RelativeConfigPath;
			string relative = Path.Combine(Path.GetDirectoryName(primary) ?? "", name);
			if (name is "Engine.ini" or "GameUserSettings.ini")
			{
				string? project = game.DefinitionId switch
				{
					"beyond-the-wire" => "WireGame",
					"brick-2-rags-2-riches" => "BRICK_2",
					"dysterra" => "Dysterra",
					"humanitz" => "HumanitZServer",
					"soulmask" => "WS",
					_ => null
				};
				if (project != null)
					relative = Path.Combine(project, "Saved", "Config", "WindowsServer", name);
			}

			ConfigFormat format = game.Format;
			if (!Path.GetExtension(primary).Equals(Path.GetExtension(name), StringComparison.OrdinalIgnoreCase)
				&& !ConfigHandler.TryGetFormatFromPath(name, out format))
				continue;

			string path = Core.ResolveConfigurationEditorPath(server, relative);
			ModPathSafety.EnsureNoLinks(path);
			yield return (path, format);
			if (game.DefinitionId == "bellwright" && name == "modloadorder.json")
				yield return (ModPathSafety.Resolve(server.InstallPath, @"Bellwright\Saved\Config\modloadorder.json"), format);
		}
	}

	internal static IReadOnlyDictionary<string, string> GetFiles(string game)
	{
		Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
		if (!TrustedGameDefinitionCatalog.TryGetPackage(game, out var package) || package == null)
			return files;

		string id = package.Definition.DefinitionId;
		var assembly = typeof(GameConfigurationLibrary).Assembly;
		foreach (var (name, resource) in Defaults(game))
		{
			using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
			files.Add(name, reader.ReadToEnd());
		}

		// Share the managed template source, including the compiled templates
		// that have no separate file in the game definition folder.
		if (GameFix.TryGetConfiguration(game, out var definition) && definition is TemplateConfigurationDefinition managed)
		{
			foreach (var template in managed.BuiltInTemplates)
				files.TryAdd(Path.GetFileName(template.RelativePath), template.Content);
		}
		else if (package.Configuration != null)
		{
			foreach (var template in package.Configuration.Templates)
				files.TryAdd(Path.GetFileName(template.RelativePath), template.Content);
		}
		else if (id == "7-days-to-die")
			files.Add("serverconfig.xml", SevenDaysToDieConfiguration.BuiltInTemplate);
		else if (id == "minecraft")
			files.Add("server.properties", MinecraftConfiguration.BuiltInJavaTemplate);

		return files;
	}
}
