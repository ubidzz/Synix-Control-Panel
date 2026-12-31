// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.UI.ServerManagement;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class NeoForgeVersionTests
{
	[Fact]
	public void CalendarReleasesOnlyOfferBuildsForTheExactMinecraftHotfix()
	{
		var catalog = MinecraftMetadataService.BuildNeoForgeCatalog([
			"26.4.0.34-beta", "26.4.1.7-beta", "26.4.1.10-beta", "26.4.10.1",
			"26.4.0.0-alpha.1+snapshot-1", "26.4.1.0-alpha.2+pre-3", "26.4.0",
			"26.3.0.119", "26.3.0.99", "26.3.0.120-beta", "26.3.0.119", "26.3.0.9-beta"
		]);

		Assert.Equal(4, catalog.Count);
		Assert.Equal(["26.4.0.34-beta"], catalog["26.4"].Builds);
		Assert.Equal(["26.4.1.10-beta", "26.4.1.7-beta"], catalog["26.4.1"].Builds);
		Assert.Equal("26.4.1.x", catalog["26.4.1"].BuildLine);
		Assert.Equal("26.4.0.x", catalog["26.4"].BuildLine);
		Assert.False(catalog["26.4.1"].HasStable);
		Assert.True(catalog["26.4.1"].HasBeta);
		Assert.Equal(["26.4.10.1"], catalog["26.4.10"].Builds);
		Assert.Equal(["26.3.0.119", "26.3.0.99", "26.3.0.120-beta", "26.3.0.9-beta"],
			catalog["26.3"].Builds);
		Assert.True(catalog["26.3"].HasStable);
		Assert.True(catalog["26.3"].HasBeta);
	}

	[Fact]
	public void LegacyReleasesMatchTheWholePatchNumber()
	{
		var catalog = MinecraftMetadataService.BuildNeoForgeCatalog([
			"21.0.1-beta", "21.1.99", "21.1.269", "21.11.48", "21.1.0.42",
			"21.1.bad", "20.6.100", "0.25w14craftmine.3-beta"
		]);

		Assert.Equal(4, catalog.Count);
		Assert.Equal(["20.6.100"], catalog["1.20.6"].Builds);
		Assert.Equal(["21.0.1-beta"], catalog["1.21"].Builds);
		Assert.Equal(["21.1.269", "21.1.99"], catalog["1.21.1"].Builds);
		Assert.Equal("21.1.x", catalog["1.21.1"].BuildLine);
		Assert.False(catalog["1.21.1"].HasBeta);
		Assert.Equal(["21.11.48"], catalog["1.21.11"].Builds);
	}

	[Fact]
	public void PickerShowsOnlyMatchingMinecraftReleasesAndLeavesLatestAlone() => WorkflowUiTest.Run(() =>
	{
		var catalog = MinecraftMetadataService.BuildNeoForgeCatalog([
			"21.1.269", "26.4.0.34-beta", "26.3.0.119", "26.4.1.7-beta", "26.3.0.9-beta",
			"26.5.0.1"
		]);
		using MinecraftVersionPicker page = new();
		page.cmbGameVersion.Items.AddRange(["latest", "26.4.1", "26.4", "26.3", "26.2", "1.21.1"]);
		page.cmbGameVersion.SelectedIndex = 0;

		Assert.Equal(["26.4.1.7-beta"], page.PopulateNeoForgeReleases(catalog, "26.4.1"));
		var choices = page.cmbGameVersion;
		Assert.Equal(["latest", "26.4.1", "26.4", "26.3", "1.21.1"], choices.Items.Cast<string>());
		Assert.Equal("latest", page.GameVersion);
		choices.FitDropDownToItems();
		Assert.True(choices.DropDownWidth > choices.Width);
		Assert.Contains("NeoForge 26.4.1.x", choices.DropDownItemLabel!("26.4.1"));
		Assert.EndsWith("Beta", choices.DropDownItemLabel("26.4.1"));
		Assert.Contains("Stable + Beta", choices.DropDownItemLabel("26.3"));
		Assert.Equal(["26.3.0.119", "26.3.0.9-beta"], page.PopulateNeoForgeReleases(catalog, "26.3"));
		Assert.Empty(page.PopulateNeoForgeReleases(catalog, "26.2"));
		Assert.Equal("latest", page.GameVersion);
		Assert.Empty(page.Controls.Find("cmbNeoForgeGameVersion", true));
		Assert.Empty(page.Controls.Find("lblNeoForgeGameVersion", true));
		Assert.Empty(page.Controls.Find("btnMatchPack", true));
		Assert.Same(choices, Assert.Single(page.Controls.Find("cmbGameVersion", true)));
	});

	[Fact]
	public void SwitchingLoadersKeepsThePinnedGameAndRestoresTheFullListForVanilla() => WorkflowUiTest.Run(() =>
	{
		using MinecraftVersionPicker page = new();
		var choices = page.cmbGameVersion;
		choices.Items.AddRange(["latest", "26.4.1", "1.21.1", "1.16.5", "1.12.2"]);
		choices.SelectedItem = "1.16.5";
		page.PopulateNeoForgeReleases(MinecraftMetadataService.BuildNeoForgeCatalog(["21.1.269"]), "1.16.5");
		Assert.Equal("1.16.5", page.GameVersion);
		Assert.Equal(["latest", "1.21.1", "1.16.5"], choices.Items.Cast<string>());
		page.FilterGameVersions(["1.16.5", "1.12.2"]);
		Assert.Equal(["latest", "1.16.5", "1.12.2"], choices.Items.Cast<string>());
		Assert.Null(choices.DropDownItemLabel);
		Assert.Equal("1.16.5", page.GameVersion);
		page.FilterGameVersions([]);
		Assert.Equal(["latest", "26.4.1", "1.21.1", "1.16.5", "1.12.2"], choices.Items.Cast<string>());
		Assert.Equal("1.16.5", page.GameVersion);
	});
}
