// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Windows.Forms;
using Synix_Control_Panel.SynixApp.Localization;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.UI.ServerManagement;
using Synix_Control_Panel.SynixEngine;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class MinecraftConsoleLifecycleTests
{
    [Theory]
    [InlineData("Java")]
    [InlineData("Bedrock")]
    public void CompletedStopClosesOnlyMatchingStandaloneConsoleOnItsUiThread(string edition) => WorkflowUiTest.Run(() =>
    {
        GameServer server = Fixture(edition);
        GameServer other = Fixture(edition);
        using MinecraftConsoleDialog console = HiddenConsole(server);
        using MinecraftConsoleDialog embedded = HiddenConsole(server, embedded: true);
        using MinecraftConsoleDialog otherConsole = HiddenConsole(other);
        int uiThread = Environment.CurrentManagedThreadId;
        int? closedThread = null;
        console.FormClosed += (_, _) => closedThread = Environment.CurrentManagedThreadId;
        bool notifiedAfterCleanup = false;
        void Observe(GameServer stopped)
        {
            if (ReferenceEquals(server, stopped))
                notifiedAfterCleanup = stopped.Status == Core.StatusManager.GetStatus(Core.ServerState.Stopped) &&
                    stopped.PID == null && stopped.RunningProcess == null && stopped.ServerProcesses.Count == 0;
        }
        MinecraftConsoleHub.ServerStopped += Observe;
        try
        {
            // This isolated fixture has no process or existing installation. Exercise
            // the real completed-stop path without touching a user's live server.
            Task<bool> stopping = Task.Run(() => Servers.Stop(server, (_, _) => { }));
            WorkflowUiTest.Pump(stopping);
            Assert.True(stopping.Result);
            WorkflowUiTest.WaitUntil(() => console.IsDisposed);
            Assert.True(notifiedAfterCleanup);
            Assert.Equal(uiThread, closedThread);
            Assert.False(embedded.IsDisposed);
            Assert.False(otherConsole.IsDisposed);
            Assert.Contains(MinecraftConsoleHub.GetSnapshot(server), line => line.Text == LocalizationManager.Get("Minecraft.Console.Stopped"));
        }
        finally { MinecraftConsoleHub.ServerStopped -= Observe; }
    });

    [Fact]
    public void QueuedStopDoesNotCloseConsoleReusedByANewRun() => WorkflowUiTest.Run(() =>
    {
        GameServer server = Fixture("Java");
        using MinecraftConsoleDialog console = HiddenConsole(server);
        server.Status = Core.StatusManager.GetStatus(Core.ServerState.Stopped);
        // Queue from a worker without processing UI messages until restart begins.
        Task.Run(() => MinecraftConsoleHub.NotifyStopped(server)).GetAwaiter().GetResult();
        server.Status = Core.StatusManager.GetStatus(Core.ServerState.Starting);
        WorkflowUiTest.Pump(Task.Delay(250));
        Assert.False(console.IsDisposed);
        server.Status = Core.StatusManager.GetStatus(Core.ServerState.Running);
        WorkflowUiTest.Pump(Task.Delay(200));
        Assert.False(console.IsDisposed);
        server.Status = Core.StatusManager.GetStatus(Core.ServerState.Stopped);
        MinecraftConsoleHub.NotifyStopped(server);
        WorkflowUiTest.WaitUntil(() => console.IsDisposed);
        // Disposed windows no longer receive lifecycle events.
        MinecraftConsoleHub.NotifyStopped(server);
        Assert.False(console.IsHandleCreated);
    });

    [Fact]
    public void LogTextAndIncompleteShutdownDoNotCloseConsole() => WorkflowUiTest.Run(() =>
    {
        GameServer server = Fixture("Java");
        using MinecraftConsoleDialog console = HiddenConsole(server);
        MinecraftConsoleHub.Publish(server, LocalizationManager.Get("Minecraft.Console.Stopped"), false);
        WorkflowUiTest.Pump(Task.Delay(200));
        Assert.False(console.IsDisposed);
        server.Status = Core.StatusManager.GetStatus(Core.ServerState.Stopping);
        MinecraftConsoleHub.NotifyStopped(server);
        WorkflowUiTest.Pump(Task.Delay(200));
        Assert.False(console.IsDisposed);
    });

    private static MinecraftConsoleDialog HiddenConsole(GameServer server, bool embedded = false)
    {
        MinecraftConsoleDialog console = new(server, embedded);
        _ = console.Handle;
        // Start the normal console line timer without showing a desktop window.
        WorkflowUiTest.Invoke(console, "OnShown", EventArgs.Empty);
        Assert.False(console.Visible);
        return console;
    }

    private static GameServer Fixture(string edition) => new()
    {
        Game = edition == "Java" ? "Minecraft" : "Minecraft Bedrock",
        MinecraftEdition = edition,
        ServerName = "Console lifecycle fixture",
        InstallPath = Path.Combine(Path.GetTempPath(), "SynixConsoleLifecycle-" + Guid.NewGuid().ToString("N")),
        Status = Core.StatusManager.GetStatus(Core.ServerState.Running)
    };
}
