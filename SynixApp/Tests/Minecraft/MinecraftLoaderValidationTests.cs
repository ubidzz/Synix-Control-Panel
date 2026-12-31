// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.SteamCMDHandler;
using Synix_Control_Panel.SynixApp.UI.ServerManagement;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class MinecraftLoaderValidationTests
{
	[Theory]
	[InlineData("NeoForge", "1.21.1", "")]
	[InlineData("Fabric", "1.21.1", "  ")]
	[InlineData("Forge", "1.20.1", null)]
	[InlineData("Quilt", "1.20.1", "latest")]
	[InlineData("Paper", "1.20.1", "Official")]
	[InlineData("Purpur", "1.20.1", "")]
	[InlineData("Folia", "1.20.1", "")]
	[InlineData("UnknownLoader", "1.21.1", "21.1.269")]
	[InlineData("", "1.21.1", "21.1.269")]
	[InlineData("NeoForge", "", "21.1.269")]
	public async Task InstallRejectsIncompleteProfilesBeforeFetchingMetadataOrWritingFiles(
		string loader, string game, string? build)
	{
		var server = new GameServer
		{
			Game = "Minecraft", MinecraftEdition = "Java", GameVersion = game,
			MinecraftLoader = loader, MinecraftLoaderVersion = build!, RequiredJavaVersion = 17,
			InstallPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))
		};
		List<string> log = [];
		Assert.Equal(-1, await MinecraftServerInstaller.InstallAsync(server, log.Add));
		Assert.False(string.IsNullOrWhiteSpace(Assert.Single(log)));
		log.Clear();
		Assert.Equal(-1, ServerInstaller.Install(server, GameDatabase.GetGame("Minecraft")!, log.Add));
		Assert.False(string.IsNullOrWhiteSpace(Assert.Single(log)));
		Assert.False(Directory.Exists(server.InstallPath));
		Assert.Equal(game, server.GameVersion);
		Assert.Equal(loader, server.MinecraftLoader);
		Assert.Equal(build, server.MinecraftLoaderVersion);
		Assert.Equal(17, server.RequiredJavaVersion);
	}

	[Theory]
	[InlineData("NeoForge", "21.1.269", "21.11.48")]
	[InlineData("Forge", "47.3.0", "47.3")]
	[InlineData("Fabric", "0.16.10", "0.16.1")]
	[InlineData("Quilt", "0.28.0-beta.1", "0.28.0")]
	[InlineData("Paper", "123", "12")]
	[InlineData("Purpur", "2245", "2244")]
	public void OnlyACompatiblePublishedBuildCanBeInstalled(string loader, string valid, string wrong)
	{
		Assert.Equal(valid, MinecraftMetadataService.ResolveSelectedBuild(valid, [valid], loader));
		foreach (string? invalid in new[] { wrong, null, "", " ", "latest", "Official" })
			Assert.Throws<InvalidOperationException>(() =>
				MinecraftMetadataService.ResolveSelectedBuild(invalid, [valid], loader));
		Assert.Throws<InvalidOperationException>(() =>
			MinecraftMetadataService.ResolveSelectedBuild(valid, [], loader));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("latest")]
	[InlineData("21.11.48")]
	public void SavedProfileNeedsAnExplicitCorrectionAndCannotUseStalePickerText(string? saved) =>
		WorkflowUiTest.Run(() =>
		{
			using var page = CreatePage("latest", "NeoForge");
			var metadata = new MinecraftMetadataService.MinecraftVersionMetadata("1.21.1", "", "", 0, 21);
			page.ApplyMinecraftBuilds("latest", "NeoForge", metadata, ["21.1.269", "21.1.268"], saved);
			Assert.Equal(-1, page.cmbMinecraftLoaderVersion.SelectedIndex);
			Assert.False(page.HasMinecraftLoaderSelection);
			Assert.NotEmpty(page.lblMinecraftRuntimeHelper.Text);
			if (saved == "21.11.48") Assert.Contains(saved, page.MinecraftMetadataError);

			page.cmbMinecraftLoaderVersion.SelectedItem = "21.1.268";
			Assert.True(page.HasMinecraftLoaderSelection);
			Assert.Empty(page.MinecraftMetadataError);
			Assert.Equal("1.21.1", page.GameVersionForInstall);
			page.cmbMinecraftLoaderVersion.SelectedIndex = -1;
			Assert.False(page.HasMinecraftLoaderSelection);
			page.cmbMinecraftLoaderVersion.SelectedIndex = page.cmbMinecraftLoaderVersion.Items.Add("21.11.48");
			Assert.False(page.HasMinecraftLoaderSelection);
			page.cmbMinecraftLoaderVersion.SelectedItem = "21.1.269";
			Assert.True(page.HasMinecraftLoaderSelection);

			page.ApplyMinecraftBuilds("1.21.1", "NeoForge", metadata, ["21.1.269"], "21.1.269");
			Assert.False(page.HasMinecraftLoaderSelection);
			page.ApplyMinecraftBuilds("latest", "Forge", metadata, ["47.3.0"], "47.3.0");
			Assert.False(page.HasMinecraftLoaderSelection);
		});

	[Fact]
	public void UnknownSavedLoaderDoesNotFallBackToVanilla() => WorkflowUiTest.Run(() =>
	{
		using var page = CreatePage("1.21.1", "Vanilla");
		WorkflowUiTest.Pump(page.RefreshMinecraftRuntimeAsync("UnknownLoader", "21.1.269"));
		Assert.False(page.HasMinecraftLoaderSelection);
		Assert.Equal(-1, page.cmbMinecraftLoader.SelectedIndex);
		Assert.Empty(page.cmbMinecraftLoaderVersion.Items);
		Assert.Contains("UnknownLoader", page.MinecraftMetadataError);
	});

	[Fact]
	public async Task VanillaAndBedrockNeedNoLoaderBuild()
	{
		Assert.Equal("Official", await MinecraftMetadataService.ResolveLoaderVersionAsync("Vanilla", "latest", null));
		WorkflowUiTest.Run(() =>
		{
			using var page = CreatePage("latest", "Vanilla");
			Assert.True(page.HasMinecraftLoaderSelection);
			Assert.Equal("latest", page.GameVersionForInstall);
			using var bedrock = new MinecraftVersionPicker("Bedrock");
			Assert.True(bedrock.IsMinecraftBedrockSelected);
			Assert.True(bedrock.HasMinecraftLoaderSelection);
			Assert.Equal("Official", bedrock.MinecraftLoaderVersion);
		});
	}

	[Fact]
	public async Task NewServerSuggestionSkipsReleasesWithoutBuildsButNeverChangesAnExplicitVersion()
	{
		string[] releases = ["latest", "26.4.1", "26.4", "26.3", "26.2"];
		List<string> queries = [];
		Task<IReadOnlyList<string>> Fetch(string game, CancellationToken token)
		{
			queries.Add(game);
			return Task.FromResult<IReadOnlyList<string>>(game == "26.3" ? ["31", "30"] : []);
		}
		Assert.Null(await MinecraftMetadataService.SuggestInitialReleaseAsync("26.4.1", "26.4.1", releases, Fetch, default));
		Assert.Empty(queries);
		var choice = await MinecraftMetadataService.SuggestInitialReleaseAsync("latest", "26.4.1", releases, Fetch, default);
		Assert.NotNull(choice);
		Assert.Equal("26.3", choice.Value.Game);
		Assert.Equal("31", choice.Value.Builds[0]);
		Assert.Equal(["26.4", "26.3"], queries);
	}

	private static MinecraftVersionPicker CreatePage(string game, string loader)
	{
		var page = new MinecraftVersionPicker(loader);
		page.cmbGameVersion.SelectedIndex = page.cmbGameVersion.Items.Add(game);
		return page;
	}
}
