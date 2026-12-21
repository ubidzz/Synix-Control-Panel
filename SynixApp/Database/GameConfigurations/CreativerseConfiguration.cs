// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.Globalization;
using System.Text.Json;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations;

internal sealed class CreativerseConfiguration : ConfigurationDefinition
{
	internal const int MaxGamePort = 65533;
	internal const int OwnerIdLength = 17;
	// Public Steam universe, individual account, desktop instance.
	internal const ulong SteamIdBase = 76561197960265728UL;

	public override string GameName => "Creativerse";
	public override string RelativePath => @"worlddata\worlds\synix\config_world.json";
	public override ConfigFormat Format => ConfigFormat.JSON;
	public override ManagedConfigurationInput SupportedInputs =>
		ManagedConfigurationInput.ServerName | ManagedConfigurationInput.MaxPlayers |
		ManagedConfigurationInput.Port | ManagedConfigurationInput.QueryPort | ManagedConfigurationInput.AppPort;
	public override IReadOnlyList<ConfigurationBinding> Bindings { get; } =
	[
		new("GamePort", c => c.Server.Port.ToString(CultureInfo.InvariantCulture), serverField: ConfigurationServerField.Port),
		new("WorldName", c => c.Server.ServerName, serverField: ConfigurationServerField.ServerName),
		new("MaxPlayers", c => c.Server.MaxPlayers.ToString(CultureInfo.InvariantCulture), serverField: ConfigurationServerField.MaxPlayers)
	];

	internal static bool IsOwnerId(string value) =>
		value.Length == OwnerIdLength && ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) &&
		id > SteamIdBase && id <= SteamIdBase + uint.MaxValue;

	// Each installation has its own world root. The stable key keeps a rename from
	// selecting another world. Only Creativerse should expand this into a full save.
	internal bool PrepareWorld(GameServer server, Func<string?>? chooseOwner)
	{
		if (server.Port is < 1024 or > MaxGamePort)
			throw InvalidSetting("GamePort (1024–65533)");

		string path = ResolveFullPath(server);
		ModPathSafety.EnsureNoLinks(path);
		ModPathSafety.EnsureNoLinks(Path.Combine(server.InstallPath, "worlddata", "backups"));
		if (File.Exists(path))
		{
			using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(path));
			JsonElement world = document.RootElement;
			if (world.ValueKind != JsonValueKind.Object ||
				!world.TryGetProperty("WorldKey", out var key) || key.ToString() != "synix")
				throw InvalidSetting("WorldKey (synix)");
			if (!world.TryGetProperty("WorldOwnerSteamId", out var owner) || !IsOwnerId(owner.ToString()))
				throw InvalidSetting("WorldOwnerSteamId (SteamID64)");
			if (!world.TryGetProperty("TemplateKey", out var template) || string.IsNullOrWhiteSpace(template.GetString()))
				throw InvalidSetting("TemplateKey");
			if (!world.TryGetProperty("Tags", out var tags) || tags.ValueKind != JsonValueKind.Array)
				throw InvalidSetting("Tags");
			return true;
		}

		string directory = Path.GetDirectoryName(path)!;
		if (server.PreserveImportedConfiguration ||
			(Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()))
			throw new InvalidDataException(LocalizationManager.Get("Configuration.Apply.NotGenerated", RelativePath));

		string? ownerId = chooseOwner?.Invoke();
		if (ownerId == null) return false;
		if (!IsOwnerId(ownerId)) throw InvalidSetting("WorldOwnerSteamId (SteamID64)");
		WriteNewFile(path, JsonSerializer.Serialize(new
		{
			GamePort = server.Port,
			PrivateServer = true,
			UsePlayerAccessFile = true,
			WorldOwnerSteamId = ownerId,
			WorldKey = "synix",
			TemplateKey = "cb20141210ed4b1590c6a1420c384f2b", // Continent 1K
			WorldName = server.ServerName,
			WorldDescription = "",
			server.MaxPlayers,
			Tags = Array.Empty<string>()
		}, new JsonSerializerOptions { WriteIndented = true }));
		return true;
	}

	private InvalidDataException InvalidSetting(string field) =>
		new(LocalizationManager.Get("GameDefinition.Error.InvalidFieldValue", RelativePath, field));
}
