// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.Localization;
using Synix_Control_Panel.SynixApp.UI.Hologram;
using Synix_Control_Panel.SynixEngine;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class HologramTests
{
    [Fact]
    public void Dashboard_HasNoRendererOrWpfReference()
    {
        var host = typeof(HologramPluginLoader).Assembly;
        Assert.DoesNotContain(host.GetReferencedAssemblies(),
            reference => reference.Name is "Synix.Hologram" or "PresentationCore" or "PresentationFramework" or "WindowsBase" or "WindowsFormsIntegration");
        Assert.DoesNotContain("Synix Control Panel.g.resources", host.GetManifestResourceNames());
    }

    [Fact]
    public void Plugin_RejectsMissingOrMismatchedFilesBeforeLoading()
    {
        var scratch = Directory.CreateTempSubdirectory("Synix-Hologram-");
        try
        {
            Assert.Throws<FileNotFoundException>(() => HologramPluginLoader.Package.VerifyFiles(scratch.FullName));
            string dll = Path.Combine(scratch.FullName, HologramPluginLoader.FileName);
            File.WriteAllText(dll, "wrong build");
            Assert.Throws<InvalidDataException>(() => HologramPluginLoader.Package.VerifyFiles(scratch.FullName));
        }
        finally { scratch.Delete(recursive: true); }
    }

    [Fact]
    public void Commands_ResolveStableIdentity_AfterRenameAndReorder_AndNeverReportUnverifiedOnline()
    {
        GameServer first = new() { ServerName = "Before", Game = "Minecraft", InstallPath = @"C:\fixture\first", Status = "Running" };
        GameServer second = new() { ServerName = "Second", Game = "Enshrouded", InstallPath = @"C:\fixture\second", Status = "Stopped" };
        List<GameServer> servers = [first, second];
        ServerPanelCommands commands = new(() => servers, () => null, () => false);
        string id = commands.Snapshot()[0].Id;
        Assert.False(commands.Snapshot()[0].Online);
        Assert.Equal(HologramText.Get("Checking"), commands.Snapshot()[0].State);
        first.StartTime = DateTime.Now.AddMinutes(-2);
        Assert.Contains(LocalizationManager.Get("Catalog.NotVerified"), commands.Snapshot()[0].State);
        Assert.False(commands.Snapshot()[0].Online);
        Assert.Equal(HologramText.Get("Unavailable"), commands.Snapshot()[0].Players);
        Assert.All(commands.Snapshot()[0].Actions.Values, action => Assert.False(action.Enabled));
        first.ServerName = "Renamed";
        servers.Reverse();
        Assert.Equal(id, commands.Snapshot()[1].Id);
        first.HasAnnouncedOnline = true;
        Assert.True(commands.Snapshot()[1].Online);
        Assert.Equal(HologramText.Get("Online"), commands.Snapshot()[1].State);
    }
}
