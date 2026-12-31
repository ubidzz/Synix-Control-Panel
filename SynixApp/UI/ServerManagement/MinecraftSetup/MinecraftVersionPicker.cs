// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftSetupLayout;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed class MinecraftVersionPicker : UserControl
{
	internal readonly ModernSettingsComboBox cmbGameVersion = Choices("cmbGameVersion");
	internal readonly ModernSettingsComboBox cmbMinecraftLoader = Choices("cmbMinecraftLoader");
	internal readonly ModernSettingsComboBox cmbMinecraftLoaderVersion = Choices("cmbMinecraftLoaderVersion");
	internal readonly Label lblMinecraftRuntimeHelper = Caption("");
	private readonly Label lblMinecraftJavaValue = Caption("");
	private readonly ModernSettingsButton _retry;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly GameServer? _existingServer;
	private bool _isLoading;
	private bool _started;
	private bool _suppressMinecraftEvents;
	private int _minecraftRequestId;
	private string[] _gameVersions = [];
	private sealed record MinecraftBuildList(string Game, string Loader,
		MinecraftMetadataService.MinecraftVersionMetadata Metadata, HashSet<string> Builds);
	private MinecraftBuildList? _minecraftBuildList;
	private string _minecraftMetadataError = string.Empty;

	internal event EventHandler? SettingsChanged;
	internal string GameVersion => cmbGameVersion.Text.Trim();
	internal bool IsMinecraftBedrockSelected { get; }
	internal string MinecraftEdition => IsMinecraftBedrockSelected ? MinecraftControlProfile.BedrockEdition : MinecraftControlProfile.JavaEdition;
	internal string MinecraftLoader => IsMinecraftBedrockSelected
		? MinecraftMetadataService.VanillaLoader
		: MinecraftMetadataService.NormalizeLoader(cmbMinecraftLoader.Text);
	internal string MinecraftLoaderVersion => IsMinecraftBedrockSelected
		? "Official"
		: cmbMinecraftLoaderVersion.Text.Trim();
	internal string SelectedRuntime => cmbMinecraftLoader.Text.Trim();
	internal int ResolvedMinecraftJavaVersion => _minecraftBuildList?.Metadata.JavaMajorVersion ?? 0;
	// Pin a modded "latest" selection to the release whose builds the user reviewed.
	internal string GameVersionForInstall => !IsMinecraftBedrockSelected &&
		_minecraftBuildList is { } list && list.Loader != MinecraftMetadataService.VanillaLoader &&
		HasMinecraftLoaderSelection ? list.Metadata.Version : GameVersion;
	internal bool IsLoadingMinecraftMetadata => _isLoading;
	internal string MinecraftMetadataError => _minecraftMetadataError;
	internal bool HasMinecraftLoaderSelection =>
		IsMinecraftBedrockSelected || MinecraftLoader == MinecraftMetadataService.VanillaLoader ||
		(!_isLoading && _minecraftMetadataError.Length == 0 && IsVerifiedMinecraftBuild());

	private bool IsVerifiedMinecraftBuild() =>
		_minecraftBuildList is { } list &&
		cmbGameVersion.SelectedIndex >= 0 && list.Game == GameVersion &&
		(list.Game == "latest" || list.Game == list.Metadata.Version) &&
		cmbMinecraftLoader.SelectedIndex >= 0 && list.Loader == MinecraftLoader &&
		cmbMinecraftLoaderVersion.SelectedIndex >= 0 &&
		list.Builds.Contains(MinecraftLoaderVersion);

	internal MinecraftVersionPicker(string runtime = "Vanilla", GameServer? existing = null)
	{
		Name = "minecraftVersionPicker";
		Margin = Padding.Empty;
		_existingServer = existing;
		IsMinecraftBedrockSelected = runtime == MinecraftControlProfile.BedrockEdition;
		_retry = Command("minecraftRetryVersions", "RetryVersions", () => _ = LoadVersionsAsync());
		var fields = Grid([0, 0], 76, 76, 0, 48);
		Controls.Add(fields);
		if (IsMinecraftBedrockSelected)
		{
			cmbGameVersion.SelectedIndex = cmbGameVersion.Items.Add(existing?.GameVersion ?? "latest");
			cmbGameVersion.Enabled = false;
			cmbMinecraftLoader.SelectedIndex = cmbMinecraftLoader.Items.Add(LocalizationManager.Get("ServerSetup.Runtime.OfficialBedrock"));
			cmbMinecraftLoader.Enabled = false;
			fields.Add(Field(Get("SoftwareLabel"), cmbMinecraftLoader), 0, 0, 2);
			fields.Add(Field(Get("ReleaseLabel"), cmbGameVersion), 1, 0, 2);
			fields.Add(lblMinecraftRuntimeHelper, 2, 0, 2);
			lblMinecraftRuntimeHelper.Text = Get("BedrockDownloadHint");
			return;
		}
		cmbMinecraftLoader.Items.AddRange(MinecraftMetadataService.JavaLoaders.ToArray());
		cmbMinecraftLoader.SelectedItem = runtime;
		fields.Add(Field(Get("SoftwareLabel"), cmbMinecraftLoader), 0);
		fields.Add(Field(Get("ReleaseLabel"), cmbGameVersion), 0, 1);
		fields.Add(Field(Get("BuildLabel"), cmbMinecraftLoaderVersion), 1);
		fields.Add(Field(Get("JavaLabel"), lblMinecraftJavaValue), 1, 1);
		fields.Add(lblMinecraftRuntimeHelper, 2, 0, 2);
		fields.Add(_retry, 3, 0);
		cmbGameVersion.SelectedIndexChanged += SelectionChanged;
		cmbMinecraftLoader.SelectedIndexChanged += SelectionChanged;
		cmbMinecraftLoaderVersion.SelectedIndexChanged += MinecraftBuildChanged;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !IsDisposed)
		{
			_minecraftRequestId++;
			_lifetime.Cancel();
			_lifetime.Dispose();
			if (IsMinecraftBedrockSelected)
			{
				_retry.Dispose();
				cmbMinecraftLoaderVersion.Dispose();
				lblMinecraftJavaValue.Dispose();
			}
		}
		base.Dispose(disposing);
	}

	private async void SelectionChanged(object? sender, EventArgs e)
	{
		if (!_started || _suppressMinecraftEvents || _isLoading || IsDisposed) return;
		await RefreshMinecraftRuntimeAsync(SelectedRuntime, null, chooseRecommendedBuild: true);
	}

	private void ApplyAvailability()
	{
		cmbGameVersion.Enabled = cmbMinecraftLoader.Enabled = _retry.Enabled = !_isLoading;
		cmbMinecraftLoaderVersion.Enabled = !_isLoading && cmbMinecraftLoaderVersion.Items.Count > 0 &&
			MinecraftLoader != MinecraftMetadataService.VanillaLoader;
		SettingsChanged?.Invoke(this, EventArgs.Empty);
	}

	internal async Task LoadVersionsAsync()
	{
		if (IsMinecraftBedrockSelected || _isLoading || IsDisposed) return;
		bool first = _gameVersions.Length == 0;
		_started = true;
		string loader = first ? _existingServer?.MinecraftLoader ?? SelectedRuntime : SelectedRuntime;
		string version = first ? _existingServer?.GameVersion ?? "latest" : GameVersion;
		if (string.IsNullOrWhiteSpace(version) || version.Equals("latest", StringComparison.OrdinalIgnoreCase)) version = "latest";
		bool restoreBuild = _existingServer != null && (first || (loader == _existingServer.MinecraftLoader && version == _existingServer.GameVersion));
		_isLoading = _suppressMinecraftEvents = true;
		_minecraftBuildList = null;
		_minecraftMetadataError = "";
		lblMinecraftRuntimeHelper.Text = Get("LoadingReleases");
		ApplyAvailability();
		try
		{
			var catalog = await MinecraftMetadataService.GetVersionCatalogAsync(_lifetime.Token);
			if (IsDisposed) return;
			_gameVersions = new[] { "latest" }.Concat(catalog.ReleaseVersions).Append(version).Distinct().ToArray();
			cmbGameVersion.DropDownItemLabel = null;
			cmbGameVersion.Items.Clear();
			cmbGameVersion.Items.AddRange(_gameVersions);
			cmbGameVersion.SelectedItem = version;
		}
		catch (Exception ex)
		{
			if (IsDisposed) return;
			_isLoading = _suppressMinecraftEvents = false;
			_minecraftMetadataError = LocalizationManager.Get("ServerSetup.Minecraft.MojangVersionsLoadFailed", ex.Message);
			lblMinecraftRuntimeHelper.Text = _minecraftMetadataError;
			ApplyAvailability();
			return;
		}
		await RefreshMinecraftRuntimeAsync(loader, restoreBuild ? _existingServer!.MinecraftLoaderVersion : null,
			chooseRecommendedBuild: !restoreBuild, suggestInitialRelease: first);
	}

	internal async Task RefreshMinecraftRuntimeAsync(
		string? preferredLoader,
		string? preferredLoaderVersion,
		bool chooseRecommendedBuild = false, bool suggestInitialRelease = false)
	{
		if (IsMinecraftBedrockSelected || IsDisposed)
			return;

		int requestId = ++_minecraftRequestId;
		bool IsCurrentRequest() => requestId == _minecraftRequestId && !IsDisposed &&
			!IsMinecraftBedrockSelected;

		_isLoading = true;
		_minecraftBuildList = null;
		string requestedGame = GameVersion;
		_minecraftMetadataError = string.Empty;
		_suppressMinecraftEvents = true;
		ApplyAvailability();
		bool versionsLoaded = false;
		try
		{
			cmbMinecraftLoader.SelectedIndex = -1;
			if (string.IsNullOrWhiteSpace(preferredLoader))
			{
				FilterGameVersions([]);
				cmbMinecraftLoaderVersion.Items.Clear();
				LocalizationManager.BindText(lblMinecraftJavaValue, "ServerSetup.Minecraft.Unavailable");
				LocalizationManager.BindText(lblMinecraftRuntimeHelper, "ServerSetup.Validation.MinecraftLoaderRequired");
				return;
			}
			string loader = MinecraftMetadataService.RequireLoader(preferredLoader);
			cmbMinecraftLoader.SelectedItem = loader;
			cmbMinecraftLoaderVersion.Items.Clear();
			cmbMinecraftLoaderVersion.Items.Add(LocalizationManager.Get(
				"ServerSetup.Minecraft.LoadingBuilds"));
			cmbMinecraftLoaderVersion.SelectedIndex = 0;
			LocalizationManager.BindText(
				lblMinecraftJavaValue,
				"ServerSetup.Minecraft.Resolving");
			LocalizationManager.BindText(
				lblMinecraftRuntimeHelper,
				loader == MinecraftMetadataService.VanillaLoader
					? "ServerSetup.Minecraft.Helper.Vanilla"
					: "ServerSetup.Minecraft.Helper.Loader",
				loader);

			var metadata = await MinecraftMetadataService.GetVersionMetadataAsync(requestedGame, _lifetime.Token);
			if (!IsCurrentRequest()) return;

			IReadOnlyList<string> compatibleBuilds;
			if (loader == MinecraftMetadataService.NeoForgeLoader)
			{
				var catalog = await MinecraftMetadataService.GetNeoForgeCatalogAsync(_lifetime.Token);
				if (!IsCurrentRequest()) return;
				compatibleBuilds = PopulateNeoForgeReleases(catalog, metadata.Version);
			}
			else
			{
				var loaderTask = MinecraftMetadataService.GetLoaderVersionsAsync(loader, metadata.Version, _lifetime.Token);
				var gamesTask = MinecraftMetadataService.GetLoaderGamesAsync(loader, _lifetime.Token);
				await Task.WhenAll(loaderTask, gamesTask);
				if (!IsCurrentRequest()) return;
				compatibleBuilds = await loaderTask;
				FilterGameVersions(await gamesTask);
			}

			versionsLoaded = true;
			if (suggestInitialRelease && _existingServer == null && compatibleBuilds.Count == 0)
			{
				using var limit = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
				limit.CancelAfter(TimeSpan.FromSeconds(15));
				var choices = cmbGameVersion.Items.Cast<string>().ToArray();
				try
				{
					var suggestion = await MinecraftMetadataService.SuggestInitialReleaseAsync(
						requestedGame, metadata.Version, choices,
						(game, token) => MinecraftMetadataService.GetLoaderVersionsAsync(loader, game, token), limit.Token);
					if (!IsCurrentRequest()) return;
					if (suggestion is { } match)
					{
						metadata = await MinecraftMetadataService.GetVersionMetadataAsync(match.Game, limit.Token);
						if (!IsCurrentRequest()) return;
						cmbGameVersion.SelectedItem = requestedGame = match.Game;
						compatibleBuilds = match.Builds;
					}
				}
				catch (OperationCanceledException) when (limit.IsCancellationRequested)
				{
					if (!IsCurrentRequest()) return;
					// Leave the version list available for manual selection.
				}
			}
			if (compatibleBuilds.Count == 0)
			{
				throw new InvalidOperationException(LocalizationManager.Get(
					"ServerSetup.Minecraft.NoCompatibleBuild",
					loader,
					metadata.Version));
			}
			ApplyMinecraftBuilds(requestedGame, loader, metadata, compatibleBuilds,
				chooseRecommendedBuild ? compatibleBuilds[0] : preferredLoaderVersion);
		}
		catch (Exception exception)
		{
			if (!IsCurrentRequest())
				return;
			if (!versionsLoaded) FilterGameVersions([]);
			_minecraftBuildList = null;
			_minecraftMetadataError = versionsLoaded ? exception.Message :
				LocalizationManager.Get("ServerSetup.Minecraft.RetryDetail", exception.Message);
			cmbMinecraftLoaderVersion.Items.Clear();
			LocalizationManager.BindText(
				lblMinecraftJavaValue,
				"ServerSetup.Minecraft.Unavailable");
			if (versionsLoaded)
				LocalizationManager.SetDataText(lblMinecraftRuntimeHelper, exception.Message);
			else
				LocalizationManager.BindText(lblMinecraftRuntimeHelper, "ServerSetup.Minecraft.Helper.Unverified");
		}
		finally
		{
			if (requestId == _minecraftRequestId && !IsDisposed)
			{
				_suppressMinecraftEvents = false;
				_isLoading = false;
				ApplyAvailability();
			}
		}
	}

	internal void ApplyMinecraftBuilds(string requestedGame, string loader,
		MinecraftMetadataService.MinecraftVersionMetadata metadata,
		IReadOnlyList<string> compatibleBuilds, string? preferredBuild)
	{
		cmbMinecraftLoaderVersion.BeginUpdate();
		try
		{
			cmbMinecraftLoaderVersion.Items.Clear();
			cmbMinecraftLoaderVersion.Items.AddRange(compatibleBuilds.Cast<object>().ToArray());
		}
		finally { cmbMinecraftLoaderVersion.EndUpdate(); }
		_minecraftBuildList = new(requestedGame, loader, metadata,
			compatibleBuilds.Where(MinecraftMetadataService.IsBuildId).ToHashSet(StringComparer.Ordinal));
		LocalizationManager.BindText(lblMinecraftJavaValue, "ServerSetup.Minecraft.JavaVersion", metadata.JavaMajorVersion);
		_minecraftMetadataError = string.Empty;
		if (loader != MinecraftMetadataService.VanillaLoader && !MinecraftMetadataService.IsBuildId(preferredBuild?.Trim()))
		{
			cmbMinecraftLoaderVersion.SelectedIndex = -1;
			LocalizationManager.BindText(lblMinecraftRuntimeHelper, "ServerSetup.Validation.MinecraftLoaderRequired");
			return;
		}
		try
		{
			cmbMinecraftLoaderVersion.SelectedItem = MinecraftMetadataService.ResolveSelectedBuild(
				preferredBuild, compatibleBuilds, loader);
			UpdateMinecraftRuntimeHelper();
		}
		catch (InvalidOperationException unavailable)
		{
			// Keep valid alternatives available, but never replace a missing or withdrawn saved build.
			cmbMinecraftLoaderVersion.SelectedIndex = -1;
			_minecraftMetadataError = unavailable.Message;
			LocalizationManager.SetDataText(lblMinecraftRuntimeHelper, unavailable.Message);
		}
	}

	internal void FilterGameVersions(IEnumerable<string> supported, Func<string, string>? label = null)
	{
		// Keep the saved release visible even when a different loader has no compatible builds.
		if (_gameVersions.Length == 0)
			_gameVersions = cmbGameVersion.Items.Cast<string>().ToArray();
		var games = supported.ToHashSet(StringComparer.Ordinal);
		string current = GameVersion;
		var choices = games.Count == 0 ? _gameVersions : _gameVersions
			.Where(game => game == "latest" || game == current || games.Contains(game)).ToArray();
		cmbGameVersion.DropDownItemLabel = label;
		if (choices.SequenceEqual(cmbGameVersion.Items.Cast<string>())) return;

		bool previous = _suppressMinecraftEvents;
		_suppressMinecraftEvents = true;
		cmbGameVersion.BeginUpdate();
		try
		{
			cmbGameVersion.Items.Clear();
			cmbGameVersion.Items.AddRange(choices);
			cmbGameVersion.SelectedItem = current;
		}
		finally
		{
			cmbGameVersion.EndUpdate();
			_suppressMinecraftEvents = previous;
		}
	}

	internal IReadOnlyList<string> PopulateNeoForgeReleases(
		IReadOnlyDictionary<string, MinecraftMetadataService.NeoForgeRelease> catalog,
		string resolvedGameVersion)
	{
		FilterGameVersions(catalog.Keys, game =>
		{
			if (!catalog.TryGetValue(game, out var release)) return game;
			string channel = (release.HasStable, release.HasBeta) switch
			{
				(true, true) => "Stable + Beta",
				(true, false) => "Stable",
				_ => "Beta"
			};
			return $"{game}   →   NeoForge {release.BuildLine}   ·   {channel}";
		});
		return MinecraftMetadataService.IsNeoForgeCompatibleVersion(resolvedGameVersion) &&
			catalog.TryGetValue(resolvedGameVersion, out var current) ? current.Builds : [];
	}

	private void MinecraftBuildChanged(object? sender, EventArgs eventArgs)
	{
		if (_isLoading || _suppressMinecraftEvents)
			return;
		if (!IsMinecraftBedrockSelected && _minecraftBuildList != null)
		{
			if (IsVerifiedMinecraftBuild())
			{
				_minecraftMetadataError = string.Empty;
				UpdateMinecraftRuntimeHelper();
			}
			else
				LocalizationManager.BindText(lblMinecraftRuntimeHelper, "ServerSetup.Validation.MinecraftLoaderRequired");
		}
		SettingsChanged?.Invoke(this, EventArgs.Empty);
	}

	private void UpdateMinecraftRuntimeHelper()
	{
		if (_minecraftBuildList == null) return;
		LocalizationManager.BindText(
			lblMinecraftRuntimeHelper,
			MinecraftLoader == MinecraftMetadataService.VanillaLoader
				? "ServerSetup.Minecraft.Helper.ResolvedVanilla"
				: "ServerSetup.Minecraft.Helper.ResolvedLoader",
			_minecraftBuildList.Metadata.Version,
			MinecraftLoader,
			MinecraftLoaderVersion,
			ResolvedMinecraftJavaVersion);
	}

}
