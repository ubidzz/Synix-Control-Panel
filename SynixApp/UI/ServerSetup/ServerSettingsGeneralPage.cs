// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.Database.GameConfigurations;
using Synix_Control_Panel.SynixApp.Design.Controls;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;
using Synix_Control_Panel.SynixEngine.Minecraft;

namespace Synix_Control_Panel.SynixApp.UI.ServerSetup
{
	public partial class ServerSettingsGeneralPage : UserControl
	{
		private GameServer? _existingServer;
		private bool _isEditMode;
		private bool _isLoading;
		private bool _suppressMinecraftEvents;
		private int _minecraftRequestId;
		private string[] _gameVersions = [];
		private sealed record MinecraftBuildList(string Game, string Loader,
			MinecraftMetadataService.MinecraftVersionMetadata Metadata, HashSet<string> Builds);
		private MinecraftBuildList? _minecraftBuildList;
		private string _minecraftMetadataError = string.Empty;

		public event EventHandler? SettingsChanged;
		public event EventHandler? GameSelectionChanged;
		public event EventHandler? MinecraftEditionChanged;

		public ServerSettingsGeneralPage()
		{
			InitializeComponent();
			btnNameCharacters.Click += (_, _) =>
			{
				if (!HasSelectedGame) return;
				using var dialog = new UI.ServerManagement.GameTextSupportDialog(SelectedGame);
				dialog.ShowDialog(FindForm());
			};
			txtName.TextChanged += SettingsControlChanged;
			cmbGame.SelectedIndexChanged += SelectedGameChanged;
			cmbGameVersion.SelectedIndexChanged += GameVersionChanged;
			cmbMinecraftLoader.SelectedIndexChanged += MinecraftLoaderChanged;
			cmbMinecraftLoaderVersion.SelectedIndexChanged += MinecraftBuildChanged;
			cmbMinecraftEdition.SelectedIndexChanged += MinecraftEditionSelectionChanged;
			chkCrossplay.CheckedChanged += SettingsControlChanged;
			cmbWorldName.SelectedIndexChanged += SettingsControlChanged;
			cmbCompetitive.SelectedIndexChanged += SettingsControlChanged;
			numMaxPlayers.ValueChanged += SettingsControlChanged;
			numRam.ValueChanged += SettingsControlChanged;
			Disposed += (_, _) => _minecraftRequestId++;
		}

		public string ServerName => txtName.Text.Trim();
		public bool HasSelectedGame => cmbGame.SelectedIndex > 0;
		public string SelectedGame => HasSelectedGame ? cmbGame.Text : string.Empty;
		public string GameVersion => cmbGameVersion.Text.Trim();
		public string WorldName => cmbWorldName.Text;
		public string GameMode => cmbCompetitive.Text;
		public int MaximumPlayers => (int)numMaxPlayers.Value;
		public int MaximumRam => (int)numRam.Value;
		public bool CrossplayEnabled => chkCrossplay.Checked;
		public string MinecraftEdition =>
			MinecraftControlProfile.NormalizeEdition(cmbMinecraftEdition.Text);
		public string MinecraftLoader => IsMinecraftBedrockSelected
			? MinecraftMetadataService.VanillaLoader
			: MinecraftMetadataService.NormalizeLoader(cmbMinecraftLoader.Text);
		public string MinecraftLoaderVersion => IsMinecraftBedrockSelected
			? "Official"
			: cmbMinecraftLoaderVersion.Text.Trim();
		public string SelectedRuntime => cmbMinecraftLoader.Text.Trim();
		public int ResolvedMinecraftJavaVersion => _minecraftBuildList?.Metadata.JavaMajorVersion ?? 0;
		// Pin a modded "latest" selection to the release whose builds the user reviewed.
		public string GameVersionForInstall => IsMinecraftSelected && !IsMinecraftBedrockSelected &&
			_minecraftBuildList is { } list && list.Loader != MinecraftMetadataService.VanillaLoader &&
			HasMinecraftLoaderSelection ? list.Metadata.Version : GameVersion;
		public bool IsLoadingMinecraftMetadata => _isLoading;
		public string MinecraftMetadataError => _minecraftMetadataError;
		public bool IsMinecraftSelected =>
			HasSelectedGame &&
			SelectedGame.Equals("Minecraft", StringComparison.OrdinalIgnoreCase);
		public bool IsMinecraftBedrockSelected =>
			IsMinecraftSelected &&
			MinecraftEdition == MinecraftControlProfile.BedrockEdition;

		public void Initialize(GameServer? existingServer)
		{
			_existingServer = existingServer;
			_isEditMode = existingServer != null;
			_suppressMinecraftEvents = true;
			try
			{
				cmbMinecraftEdition.Items.Clear();
				cmbMinecraftEdition.Items.AddRange([
					MinecraftControlProfile.JavaEdition,
					MinecraftControlProfile.BedrockEdition
				]);
				cmbMinecraftEdition.SelectedItem = MinecraftControlProfile.JavaEdition;

				cmbGame.Items.Clear();
				cmbGame.Items.Add(LocalizationManager.Get(
					"ServerSetup.GamePicker.Placeholder"));
				foreach (GameInfo game in GameDatabase.GetGameList().OrderBy(game => game.Game))
					cmbGame.Items.Add(game.Game);
			}
			finally
			{
				_suppressMinecraftEvents = false;
			}
		}

		public void LoadServer(GameServer server, GameInfo? gameData)
		{
			ArgumentNullException.ThrowIfNull(server);
			_isLoading = true;
			_suppressMinecraftEvents = true;
			try
			{
				txtName.Text = server.ServerName ?? string.Empty;
				int gameIndex = cmbGame.FindStringExact(server.Game);
				if (gameIndex >= 0)
					cmbGame.SelectedIndex = gameIndex;
				if (GameDatabase.IsMinecraft(server.Game))
				{
					SelectComboBoxValue(
						cmbMinecraftEdition,
						MinecraftControlProfile.NormalizeEdition(server.MinecraftEdition),
						MinecraftControlProfile.JavaEdition);
				}

				chkCrossplay.Checked = server.CrossplayEnabled;
				numMaxPlayers.Value = Math.Clamp(
					server.MaxPlayers,
					numMaxPlayers.Minimum,
					numMaxPlayers.Maximum);
				cmbGameVersion.Text = server.GameVersion ?? "latest";
				numRam.Value = Math.Clamp(
					server.MaxRam,
					numRam.Minimum,
					numRam.Maximum);
				if (gameData != null)
				{
					string worldName = ServerSettingsWorldPage.IsSevenDaysToDie(gameData)
						? SevenDaysToDieConfiguration.NormalizeWorldName(server.WorldName)
						: server.WorldName ?? string.Empty;
					PopulateMaps(gameData, worldName);
					PopulateGameModes(gameData, server.GameMode ?? "PVE");
					ConfigureForGame(gameData);
				}
				cmbGame.Enabled = false;
			}
			finally
			{
				_suppressMinecraftEvents = false;
				_isLoading = false;
			}
		}

		public void SelectNoGame()
		{
			_isLoading = true;
			try
			{
				cmbGame.SelectedIndex = 0;
			}
			finally
			{
				_isLoading = false;
			}
		}

		public void RefreshLocalizedPresentation()
		{
			btnNameCharacters.Text = GameTextSupportCatalog.TitleSummary(SelectedGame);
			if (cmbGame.Items.Count > 0)
			{
				bool noGameSelected = cmbGame.SelectedIndex == 0;
				cmbGame.Items[0] = LocalizationManager.Get(
					"ServerSetup.GamePicker.Placeholder");
				if (noGameSelected)
					cmbGame.SelectedIndex = 0;
			}
			RefreshCompatibilityVerification(
				HasSelectedGame ? SelectedGame : null);
		}

		public void ConfigureForGame(GameInfo? gameData)
		{
			btnNameCharacters.Enabled = gameData != null;
			btnNameCharacters.Text = GameTextSupportCatalog.TitleSummary(gameData?.Game);
			ConfigureMaximumPlayersInput(gameData);
			ConfigureRuntimeCard(gameData);
			GameManagementCapability capabilities = gameData == null
				? GameManagementCapability.None
				: GameFix.GetManagementCapabilities(gameData);
			if (gameData != null &&
				GameDatabase.IsMinecraft(gameData.Game) &&
				IsMinecraftBedrockSelected)
			{
				capabilities =
					GameManagementCapability.GameMode |
					GameManagementCapability.MaxPlayers |
					GameManagementCapability.WorldName |
					GameManagementCapability.GameVersion;
			}

			bool Supports(GameManagementCapability capability) =>
				(capabilities & capability) != 0;
			cmbCompetitive.Tag = Supports(GameManagementCapability.GameMode);
			numMaxPlayers.Tag = Supports(GameManagementCapability.MaxPlayers);
			cmbWorldName.Tag = Supports(GameManagementCapability.WorldName);
			cmbGameVersion.Tag = Supports(GameManagementCapability.GameVersion);
			numRam.Tag = Supports(GameManagementCapability.Ram);
			bool supportsCrossplay = Supports(GameManagementCapability.Crossplay);
			chkCrossplay.Tag = supportsCrossplay;
			lblCrossplay.Visible = supportsCrossplay;
			chkCrossplay.Visible = supportsCrossplay;
		}

		public void ApplyAvailability(bool hasGame)
		{
			cmbCompetitive.Enabled = hasGame && cmbCompetitive.Tag is true;
			numMaxPlayers.Enabled = hasGame && numMaxPlayers.Tag is true;
			cmbWorldName.Enabled = hasGame && cmbWorldName.Tag is true;
			cmbGame.Enabled = !_isEditMode && !_isLoading;
			cmbGameVersion.Enabled = hasGame && cmbGameVersion.Tag is true && !_isLoading;
			cmbMinecraftEdition.Enabled = !_isLoading;
			numRam.Enabled = hasGame && numRam.Tag is true;
			chkCrossplay.Enabled = hasGame && chkCrossplay.Tag is true;
			bool supportsFramework = GameDatabase.GetGame(SelectedGame)?
				.SupportedServerFrameworks.Count > 0;
			cmbMinecraftLoader.Enabled =
				(IsMinecraftSelected || supportsFramework) &&
				!IsMinecraftBedrockSelected &&
				!_isLoading;
			cmbMinecraftLoaderVersion.Enabled = IsMinecraftSelected &&
				!IsMinecraftBedrockSelected && cmbMinecraftLoaderVersion.Items.Count > 0 &&
				!_isLoading &&
				!MinecraftLoader.Equals(
					MinecraftMetadataService.VanillaLoader,
					StringComparison.OrdinalIgnoreCase);
		}

		public void PopulateMaps(GameInfo gameData, string selectedMap)
		{
			cmbWorldName.Items.Clear();
			if (gameData.Maps != null)
			{
				foreach (string map in gameData.Maps)
					cmbWorldName.Items.Add(map);
			}
			if (!string.IsNullOrWhiteSpace(selectedMap) &&
				!cmbWorldName.Items.Contains(selectedMap))
			{
				cmbWorldName.Items.Add(selectedMap);
			}
			if (!string.IsNullOrWhiteSpace(selectedMap))
				cmbWorldName.SelectedItem = selectedMap;
			else if (cmbWorldName.Items.Count > 0)
				cmbWorldName.SelectedIndex = 0;
		}

		public void PopulateGameModes(GameInfo gameData, string selectedMode)
		{
			cmbCompetitive.Items.Clear();
			if (GameDatabase.IsMinecraft(gameData.Game))
			{
				selectedMode = MinecraftControlProfile.NormalizeGameMode(selectedMode);
				foreach (string mode in MinecraftControlProfile.GameModes)
					if (!IsMinecraftBedrockSelected || mode != "Spectator") cmbCompetitive.Items.Add(mode);
				if (IsMinecraftBedrockSelected && selectedMode == "Spectator") selectedMode = MinecraftControlProfile.SurvivalGameMode;
			}
			else if (gameData.GameModes != null)
			{
				foreach (string mode in gameData.GameModes)
					cmbCompetitive.Items.Add(mode);
			}
			if (!string.IsNullOrWhiteSpace(selectedMode) &&
				!cmbCompetitive.Items.Contains(selectedMode))
			{
				cmbCompetitive.Items.Add(selectedMode);
			}
			if (!string.IsNullOrWhiteSpace(selectedMode))
				cmbCompetitive.SelectedItem = selectedMode;
			else if (cmbCompetitive.Items.Count > 0)
				cmbCompetitive.SelectedIndex = 0;
		}

		public bool HasMinecraftLoaderSelection =>
			IsMinecraftBedrockSelected || MinecraftLoader == MinecraftMetadataService.VanillaLoader ||
			(!_isLoading && _minecraftMetadataError.Length == 0 && IsVerifiedMinecraftBuild());

		private bool IsVerifiedMinecraftBuild() =>
			_minecraftBuildList is { } list &&
			cmbGameVersion.SelectedIndex >= 0 && list.Game == GameVersion &&
			(list.Game == "latest" || list.Game == list.Metadata.Version) &&
			cmbMinecraftLoader.SelectedIndex >= 0 && list.Loader == MinecraftLoader &&
			cmbMinecraftLoaderVersion.SelectedIndex >= 0 &&
			list.Builds.Contains(MinecraftLoaderVersion);

		public void RefreshCompatibilityVerification(string? game)
		{
			GameCompatibilityVerification verification = Core.GetGameCompatibility(game);
			UpdateCompatibilityLabel(
				lblInstallVerification,
				"VerificationStep.Install",
				verification.Install);
			UpdateCompatibilityLabel(
				lblStartVerification,
				"VerificationStep.Start",
				verification.Start);
			UpdateCompatibilityLabel(
				lblStopVerification,
				"VerificationStep.Stop",
				verification.Stop);
			UpdateCompatibilityLabel(
				lblMonitoringVerification,
				"VerificationStep.Monitoring",
				verification.Monitoring);
			GameVerificationEvidence? lastTested = verification.LastTested;
			if (lastTested == null)
			{
				LocalizationManager.BindText(
					lblLastTestedVersion,
					"ServerSetup.Verification.LastTested.Unverified");
				lblLastTestedVersion.ForeColor = Color.FromArgb(158, 172, 194);
				return;
			}

			LocalizationManager.BindText(
				lblLastTestedVersion,
				"ServerSetup.Verification.LastTested.Verified",
				lastTested.SynixVersion,
				lastTested.VerifiedAtUtc.ToLocalTime());
			lblLastTestedVersion.ForeColor = Color.FromArgb(32, 214, 199);
		}

		public async Task InitializeExistingMinecraftSelectionAsync()
		{
			if (_existingServer == null || !IsMinecraftSelected || IsDisposed)
				return;
			GameInfo? gameData = GameDatabase.GetGame(_existingServer.Game);
			if (gameData == null)
				return;

			try
			{
				await PopulateVersionsAsync(gameData, _existingServer.GameVersion ?? "latest");
				if (IsMinecraftBedrockSelected)
				{
					ConfigureRuntimeCard(gameData);
					return;
				}
				await RefreshMinecraftRuntimeAsync(
					_existingServer.MinecraftLoader,
					_existingServer.MinecraftLoaderVersion);
			}
			catch (Exception exception)
			{
				_minecraftMetadataError = LocalizationManager.Get(
					"ServerSetup.Minecraft.MetadataLoadFailed",
					exception.Message);
				SettingsChanged?.Invoke(this, EventArgs.Empty);
			}
		}

		public async Task PopulateVersionsAsync(GameInfo gameData, string selectedVersion)
		{
			bool wasSuppressed = _suppressMinecraftEvents;
			_suppressMinecraftEvents = true;
			bool fetchReleases = gameData.Game.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase) &&
				!IsMinecraftBedrockSelected;
			if (fetchReleases)
			{
				_isLoading = true;
				ApplyAvailability(HasSelectedGame);
			}
			try
			{
				_minecraftBuildList = null;
				_gameVersions = [];
				cmbGameVersion.DropDownItemLabel = null;
				cmbGameVersion.Items.Clear();
				cmbGameVersion.Items.Add("latest");
				if (fetchReleases)
				{
					try
					{
						MinecraftMetadataService.MinecraftVersionCatalog catalog =
							await MinecraftMetadataService.GetVersionCatalogAsync();
						if (IsDisposed)
							return;
						foreach (string releaseVersion in catalog.ReleaseVersions)
							cmbGameVersion.Items.Add(releaseVersion);
					}
					catch (Exception exception)
					{
						_minecraftMetadataError = LocalizationManager.Get(
							"ServerSetup.Minecraft.MojangVersionsLoadFailed",
							exception.Message);
					}
				}

				string version = selectedVersion.Equals(
					"latest",
					StringComparison.OrdinalIgnoreCase)
						? "latest"
						: selectedVersion;
				if (!string.IsNullOrWhiteSpace(version) &&
					!cmbGameVersion.Items.Contains(version))
				{
					cmbGameVersion.Items.Add(version);
				}
				_gameVersions = cmbGameVersion.Items.Cast<string>().ToArray();
				if (!string.IsNullOrWhiteSpace(version))
					cmbGameVersion.SelectedItem = version;
				else if (cmbGameVersion.Items.Count > 0)
					cmbGameVersion.SelectedIndex = 0;
			}
			finally
			{
				if (!IsDisposed)
				{
					_suppressMinecraftEvents = wasSuppressed;
					if (fetchReleases)
					{
						_isLoading = false;
						ApplyAvailability(HasSelectedGame);
					}
				}
			}
		}

		public async Task RefreshMinecraftRuntimeAsync(
			string? preferredLoader,
			string? preferredLoaderVersion,
			bool chooseRecommendedBuild = false, bool suggestInitialRelease = false)
		{
			if (!IsMinecraftSelected || IsMinecraftBedrockSelected || IsDisposed)
				return;

			int requestId = ++_minecraftRequestId;
			bool IsCurrentRequest() => requestId == _minecraftRequestId && !IsDisposed &&
				IsMinecraftSelected && !IsMinecraftBedrockSelected;

			_isLoading = true;
			_minecraftBuildList = null;
			string requestedGame = GameVersion;
			_minecraftMetadataError = string.Empty;
			_suppressMinecraftEvents = true;
			ConfigureRuntimeCard(GameDatabase.GetGame("Minecraft"));
			ApplyAvailability(HasSelectedGame);
			SettingsChanged?.Invoke(this, EventArgs.Empty);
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

				var metadata = await MinecraftMetadataService.GetVersionMetadataAsync(requestedGame);
				if (!IsCurrentRequest()) return;

				IReadOnlyList<string> compatibleBuilds;
				if (loader == MinecraftMetadataService.NeoForgeLoader)
				{
					var catalog = await MinecraftMetadataService.GetNeoForgeCatalogAsync();
					if (!IsCurrentRequest()) return;
					compatibleBuilds = PopulateNeoForgeReleases(catalog, metadata.Version);
				}
				else
				{
					var loaderTask = MinecraftMetadataService.GetLoaderVersionsAsync(loader, metadata.Version);
					var gamesTask = MinecraftMetadataService.GetLoaderGamesAsync(loader);
					await Task.WhenAll(loaderTask, gamesTask);
					if (!IsCurrentRequest()) return;
					compatibleBuilds = await loaderTask;
					FilterGameVersions(await gamesTask);
				}

				versionsLoaded = true;
				if (suggestInitialRelease && _existingServer == null && compatibleBuilds.Count == 0)
				{
					using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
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
					// The rest of the setup form validates on a timer. These choices are ready now.
					ApplyAvailability(HasSelectedGame);
					SettingsChanged?.Invoke(this, EventArgs.Empty);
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
			// The identity picker owns the game version. Never silently replace a saved release
			// when switching loaders, even when that release has no compatible builds.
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
			if (IsMinecraftSelected && !IsMinecraftBedrockSelected && _minecraftBuildList != null)
			{
				if (IsVerifiedMinecraftBuild())
				{
					_minecraftMetadataError = string.Empty;
					UpdateMinecraftRuntimeHelper();
				}
				else
					LocalizationManager.BindText(lblMinecraftRuntimeHelper, "ServerSetup.Validation.MinecraftLoaderRequired");
			}
			SettingsControlChanged(sender, eventArgs);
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

		public async Task ApplyMinecraftEditionDefaultsAsync(GameInfo gameData)
		{
			ConfigureRuntimeCard(gameData);
			PopulateGameModes(
				gameData,
				_existingServer?.GameMode ?? MinecraftControlProfile.SurvivalGameMode);
			await PopulateVersionsAsync(gameData, "latest");
			if (!IsMinecraftBedrockSelected)
			{
				await RefreshMinecraftRuntimeAsync(
					MinecraftMetadataService.VanillaLoader,
					"Official");
			}
		}

		private void ConfigureRuntimeCard(GameInfo? gameData)
		{
			bool isMinecraft = gameData?.Game.Equals(
				"Minecraft",
				StringComparison.OrdinalIgnoreCase) == true;
			bool supportsFramework = gameData?.SupportedServerFrameworks.Count > 0;
			bool visible = isMinecraft || supportsFramework;
			int loaderLeft = isMinecraft ? cmbMinecraftEdition.Right + LogicalToDeviceUnits(20) : cmbMinecraftEdition.Left;
			lblMinecraftLoader.Left = cmbMinecraftLoader.Left = loaderLeft;
			cmbMinecraftLoader.Width = isMinecraft ? LogicalToDeviceUnits(186) : LogicalToDeviceUnits(260);
			cardMinecraftRuntime.Visible = visible;
			cardCompatibility.Location = visible
				? new Point(0, cardMinecraftRuntime.Bottom + 16)
				: new Point(0, 242);

			if (isMinecraft)
			{
				LocalizationManager.BindText(
					lblMinecraftRuntimeTitle,
					"ServerSetup.Runtime.Minecraft.Title");
				bool bedrock = IsMinecraftBedrockSelected;
				lblMinecraftEdition.Visible = true;
				cmbMinecraftEdition.Visible = true;
				LocalizationManager.BindText(
					lblMinecraftLoader,
					bedrock
						? "ServerSetup.Runtime.ServerPackage"
						: "ServerSetup.Runtime.Loader");
				lblMinecraftLoaderVersion.Visible = !bedrock;
				cmbMinecraftLoaderVersion.Visible = !bedrock;
				lblMinecraftJava.Visible = !bedrock;
				lblMinecraftJavaValue.Visible = !bedrock;
				if (bedrock)
				{
					_minecraftBuildList = null;
					cmbMinecraftLoader.Items.Clear();
					cmbMinecraftLoader.Items.Add(LocalizationManager.Get(
						"ServerSetup.Runtime.OfficialBedrock"));
					cmbMinecraftLoader.SelectedIndex = 0;
					cmbMinecraftLoader.Enabled = false;
					LocalizationManager.BindText(
						lblMinecraftRuntimeHelper,
						"ServerSetup.Minecraft.Helper.Bedrock");
				}
				else if (!cmbMinecraftLoader.Items.Cast<string>().SequenceEqual(MinecraftMetadataService.JavaLoaders))
				{
					cmbMinecraftLoader.Items.Clear();
					cmbMinecraftLoader.Items.AddRange(MinecraftMetadataService.JavaLoaders.ToArray());
				}
			}
			else if (supportsFramework && gameData != null)
			{
				LocalizationManager.BindText(
					lblMinecraftRuntimeTitle,
					"ServerSetup.Runtime.Framework.Title");
				lblMinecraftEdition.Visible = false;
				cmbMinecraftEdition.Visible = false;
				LocalizationManager.BindText(
					lblMinecraftLoader,
					"ServerSetup.Runtime.Framework");
				lblMinecraftLoaderVersion.Visible = false;
				cmbMinecraftLoaderVersion.Visible = false;
				lblMinecraftJava.Visible = false;
				lblMinecraftJavaValue.Visible = false;
				cmbMinecraftLoader.Items.Clear();
				cmbMinecraftLoader.Items.Add("Vanilla");
				foreach (string framework in gameData.SupportedServerFrameworks)
					cmbMinecraftLoader.Items.Add(framework);
				SelectComboBoxValue(
					cmbMinecraftLoader,
					_existingServer?.ServerFramework ?? "Vanilla",
					"Vanilla");
				LocalizationManager.BindText(
					lblMinecraftRuntimeHelper,
					"ServerSetup.Runtime.Framework.Helper");
			}

			if (!visible)
			{
				lblMinecraftEdition.Visible = false;
				cmbMinecraftEdition.Visible = false;
				_minecraftRequestId++;
				_suppressMinecraftEvents = false;
				_isLoading = false;
				_minecraftMetadataError = string.Empty;
				_minecraftBuildList = null;
			}
		}

		private void ConfigureMaximumPlayersInput(GameInfo? gameData)
		{
			int maximum = gameData?.MaximumPlayers ?? GameDefinition.DefaultMaximumPlayers;
			if (maximum > numMaxPlayers.Maximum)
				numMaxPlayers.Maximum = maximum;
			if (numMaxPlayers.Value > maximum)
				numMaxPlayers.Value = maximum;
			numMaxPlayers.Maximum = maximum;
			LocalizationManager.BindText(
				MaxPlayerLabel,
				maximum < GameDefinition.DefaultMaximumPlayers
					? "ServerSetup.MaxPlayers.Limited"
					: "ServerSetup.MaxPlayers.Label",
				maximum);
		}

		private static void UpdateCompatibilityLabel(
			Label label,
			string actionResourceKey,
			GameVerificationEvidence? evidence)
		{
			bool verified = evidence != null;
			LocalizationManager.BindText(
				label,
				verified
					? "ServerSetup.Verification.Verified"
					: "ServerSetup.Verification.Unverified",
				LocalizationManager.Get(actionResourceKey));
			label.ForeColor = verified
				? Color.FromArgb(32, 214, 199)
				: Color.FromArgb(158, 172, 194);
		}

		private async void GameVersionChanged(object? sender, EventArgs eventArgs)
		{
			if (_suppressMinecraftEvents) return;
			SettingsControlChanged(sender, eventArgs);
			if (!_isLoading && IsMinecraftSelected)
				await RefreshMinecraftRuntimeAsync(cmbMinecraftLoader.Text, null, chooseRecommendedBuild: true);
		}

		private async void MinecraftLoaderChanged(object? sender, EventArgs eventArgs)
		{
			SettingsControlChanged(sender, eventArgs);
			if (!_isLoading && !_suppressMinecraftEvents && IsMinecraftSelected)
				await RefreshMinecraftRuntimeAsync(cmbMinecraftLoader.Text, null, chooseRecommendedBuild: true);
		}

		private async void MinecraftEditionSelectionChanged(
			object? sender,
			EventArgs eventArgs)
		{
			SettingsControlChanged(sender, eventArgs);
			if (_isLoading || _suppressMinecraftEvents || !IsMinecraftSelected)
				return;
			GameInfo? minecraft = GameDatabase.GetGame("Minecraft");
			if (minecraft == null)
				return;

			try
			{
				_suppressMinecraftEvents = true;
				await ApplyMinecraftEditionDefaultsAsync(minecraft);
			}
			finally
			{
				_suppressMinecraftEvents = false;
			}
			MinecraftEditionChanged?.Invoke(this, EventArgs.Empty);
		}

		private void SelectedGameChanged(object? sender, EventArgs eventArgs)
		{
			if (!_isLoading)
				GameSelectionChanged?.Invoke(this, EventArgs.Empty);
			SettingsControlChanged(sender, eventArgs);
		}

		private void SettingsControlChanged(object? sender, EventArgs eventArgs)
		{
			if (!_isLoading)
				SettingsChanged?.Invoke(this, EventArgs.Empty);
		}

		private static void SelectComboBoxValue(
			ComboBox comboBox,
			string value,
			string fallback)
		{
			if (comboBox.Items.Contains(value))
				comboBox.SelectedItem = value;
			else if (comboBox.Items.Contains(fallback))
				comboBox.SelectedItem = fallback;
			else if (comboBox.Items.Count > 0)
				comboBox.SelectedIndex = 0;
		}
	}
}
