// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;
using System.ComponentModel.Design;
using System.Reflection;
using System.Windows.Forms;
using Synix_Control_Panel.SynixApp.Design.Controls;
using Synix_Control_Panel.SynixApp.UI.Dashboard;
using Synix_Control_Panel.SynixApp.UI.Firewall;
using Synix_Control_Panel.SynixApp.UI.Settings;
using Synix_Control_Panel.SynixEngine;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class FirewallPluginTests
{
    [Fact]
    public void PluginBlocksStandaloneUntilTheDashboardReleasesTheMonitor()
    {
        string name = $@"Local\SynixFirewall.Test.{Guid.NewGuid():N}";
        using (var plugin = new FirewallInstance(name))
        {
            Assert.False(EventWaitHandle.TryOpenExisting(name, out _));
            Assert.True(plugin.TryAcquire(showStandalone: false));
            Assert.True(plugin.TryAcquire(showStandalone: true));
            // Same single-instance check used by the standalone EXE, including tray startup.
            using var standalone = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool first);
            Assert.False(first);
            Assert.False(standalone.WaitOne(0));
            standalone.Set();
            Assert.True(plugin.TryAcquire(showStandalone: false));
        }
        using var next = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool allowed);
        Assert.True(allowed);
    }

    [Fact]
    public async Task SimultaneousFirewallLaunchesHaveOneOwner()
    {
        string name = $@"Local\SynixFirewall.Test.{Guid.NewGuid():N}";
        using var plugin = new FirewallInstance(name);
        using var start = new ManualResetEventSlim();
        var acquire = Task.Run(() => { start.Wait(); return plugin.TryAcquire(false); });
        start.Set();
        using var standalone = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool first);
        Assert.NotEqual(first, await acquire);
    }

    [Fact]
    public void TrayExitStopsOnlyThePluginAndReleasesItsInstanceUntilExplicitlyOpened()
    {
        WorkflowUiTest.Run(() =>
        {
            var original = LicenseManager.CurrentContext;
            try
            {
                LicenseManager.CurrentContext = new DesigntimeLicenseContext();
                using var dashboard = new MainGUI();
                static FieldInfo Field(string field) => typeof(MainGUI).GetField(field,
                    BindingFlags.Instance | BindingFlags.NonPublic)!;
                var name = $@"Local\SynixFirewall.Test.{Guid.NewGuid():N}";
                using var instance = new FirewallInstance(name);
                Assert.True(instance.TryAcquire(false));
                Field("_firewallInstance").SetValue(dashboard, instance);
                using var button = new SynixButton();
                Field("_firewallButton").SetValue(dashboard, button);
                using var menu = Assert.IsType<ContextMenuStrip>(WorkflowUiTest.Invoke(dashboard, "CreateFirewallTrayMenu"));
                using var tray = new NotifyIcon { ContextMenuStrip = menu };
                Field("_firewallTray").SetValue(dashboard, tray);
                var view = new View();
                using var session = new FirewallSession(() => view, _ => Assert.Fail(), () => Assert.Fail());
                session.StartBackground();
                Field("_firewallSession").SetValue(dashboard, session);
                Field("_firewallLoading").SetValue(dashboard, Task.FromResult<IFirewallPlugin>(new Plugin(view)));
                Assert.Equal("Open Synix Firewall", menu.Items[0].Text);
                Assert.Equal("Exit Firewall", menu.Items[2].Text);
                menu.Items[0].PerformClick();
                Assert.Equal(1, view.Shows);
                view.Back();
                menu.Items[2].PerformClick();
                Assert.Equal(1, view.Closes);
                Assert.False(dashboard.IsDisposed);
                Assert.False(button.IsDisposed);
                Assert.Contains("stopped", button.AccessibleDescription);
                Assert.True(menu.IsDisposed);
                Assert.Null(Field("_firewallTray").GetValue(dashboard));
                Assert.Null(Field("_firewallSession").GetValue(dashboard));
                Assert.Null(Field("_firewallLoading").GetValue(dashboard));
                Assert.False(EventWaitHandle.TryOpenExisting(name, out _));

                // A background refresh must not reacquire, signal or wait for the standalone copy.
                using var standalone = new EventWaitHandle(false, EventResetMode.AutoReset, name);
                WorkflowUiTest.Invoke(dashboard, "StartFirewall", false);
                Assert.Null(Field("_standaloneWatch").GetValue(dashboard));
                Assert.False(standalone.WaitOne(0));
                WorkflowUiTest.Invoke(dashboard, "ShowFirewall");
                Assert.True(standalone.WaitOne(0));
                WorkflowUiTest.Invoke(dashboard, "DisposeFirewallMode");
            }
            finally { LicenseManager.CurrentContext = original; }
        });
    }

    [Fact]
    public void StandaloneSuppressesPluginAndTrayUntilExit()
    {
        if (!FirewallPluginLoader.IsInstalled) return;
        WorkflowUiTest.Run(() =>
        {
            string name = $@"Local\SynixFirewall.Test.{Guid.NewGuid():N}";
            using var instance = new FirewallInstance(name);
            var original = LicenseManager.CurrentContext;
            try
            {
                LicenseManager.CurrentContext = new DesigntimeLicenseContext();
                using var dashboard = new MainGUI();
                static FieldInfo Field(string field) => typeof(MainGUI).GetField(field,
                    BindingFlags.Instance | BindingFlags.NonPublic)!;
                Field("_firewallInstance").SetValue(dashboard, instance);
                Field("_firewallReady").SetValue(dashboard, true);
                try
                {
                    using (var standalone = new EventWaitHandle(false, EventResetMode.AutoReset, name))
                    {
                        WorkflowUiTest.Invoke(dashboard, "RefreshFirewallMode");
                        WorkflowUiTest.Invoke(dashboard, "RefreshFirewallMode");
                        var button = Assert.IsType<SynixButton>(Assert.Single(dashboard.Controls.Find("btnFirewall", true)));
                        Assert.Contains("Standalone", button.AccessibleDescription);
                        Assert.False(standalone.WaitOne(0));
                        WorkflowUiTest.Invoke(dashboard, "ShowFirewall");
                        Assert.True(standalone.WaitOne(0));
                        Assert.Null(Field("_firewallLoading").GetValue(dashboard));
                        Assert.Null(Field("_firewallTray").GetValue(dashboard));
                        Assert.Null(Field("_firewallSession").GetValue(dashboard));
                        button.Image = null; // Keep the fixture out of the user's tray.
                    }
                    var view = new View();
                    Field("_firewallLoading").SetValue(dashboard, Task.FromResult<IFirewallPlugin>(new Plugin(view)));
                    WorkflowUiTest.WaitUntil(() => view.Starts == 1);
                    Assert.Equal(0, view.Shows);
                    Assert.Null(Field("_standaloneWatch").GetValue(dashboard));
                    WorkflowUiTest.Invoke(dashboard, "ShowFirewall");
                    Assert.Equal(1, view.Shows);
                    Assert.Equal(1, view.Starts);
                }
                finally { WorkflowUiTest.Invoke(dashboard, "DisposeFirewallMode"); }
                Assert.False(EventWaitHandle.TryOpenExisting(name, out _));
            }
            finally { LicenseManager.CurrentContext = original; }
        });
    }

    [Fact]
    public void FirewallMonitorRejectsInvalidLaunchesWithoutStartingTheControlPanel()
    {
        string nonce = Guid.NewGuid().ToString("N");
        const string mode = "--synix-firewall-monitor";
        Assert.Equal(1, FirewallPluginLoader.RunMonitor([mode]));
        Assert.Equal(1, FirewallPluginLoader.RunMonitor([mode, "0", nonce]));
        Assert.Equal(1, FirewallPluginLoader.RunMonitor([mode, Environment.ProcessId.ToString(), nonce]));
        Assert.Equal(1, FirewallPluginLoader.RunMonitor([mode, "1", "invalid"]));
        Assert.Equal(1, FirewallPluginLoader.RunMonitor([mode, "1", nonce, "extra"]));
        Assert.Equal(1, FirewallPluginLoader.RunMonitor(["--synix-firewall-session", "1", nonce]));
    }

    [Fact]
    public void FirewallSessionRejectsInvalidLaunchesWithoutLoadingPlugins()
    {
        string nonce = Guid.NewGuid().ToString("N");
        const string mode = "--synix-firewall-session";
        Assert.Equal(1, FirewallPluginLoader.RunAdminSession([mode]));
        Assert.Equal(1, FirewallPluginLoader.RunAdminSession([mode, "-1", nonce]));
        Assert.Equal(1, FirewallPluginLoader.RunAdminSession([mode, "1", "invalid"]));
        Assert.Equal(1, FirewallPluginLoader.RunAdminSession([mode, "1", nonce, "extra"]));
        Assert.Equal(1, FirewallPluginLoader.RunAdminSession(["--synix-firewall-country", "1", nonce]));
    }

    [Fact]
    public void BackgroundMonitorStartsOnceWithoutTakingOverTheDashboard()
    {
        var window = new View();
        var changes = new List<(FirewallMonitorState, int)>();
        using (var session = new FirewallSession(() => window, _ => Assert.Fail("Dashboard hidden"),
            () => Assert.Fail("Dashboard restored"), (state, count) => changes.Add((state, count))))
        {
            session.StartBackground();
            session.StartBackground();
            Assert.Equal(1, window.Starts);
            Assert.Equal(0, window.Shows);
            Assert.False(window.IsVisible);
            Assert.False(session.Active);
            window.Report(FirewallMonitorState.Live, 2);
            Assert.Equal((FirewallMonitorState.Live, 2), Assert.Single(changes));
        }
        Assert.Equal(1, window.Closes);
        window.Report(FirewallMonitorState.Paused, 0);
        Assert.Single(changes);
    }

    [Fact]
    public void FailedBackgroundStartCleansUpAndCanBeRetried()
    {
        var window = new View { FailMonitor = true };
        using var session = new FirewallSession(() => window, _ => Assert.Fail(), () => Assert.Fail());
        Assert.Throws<InvalidOperationException>(session.StartBackground);
        Assert.False(session.Active);
        Assert.Equal(1, window.Closes);
        window.FailMonitor = false;
        session.Open();
        Assert.Equal(2, window.Starts);
        Assert.Equal(1, window.Shows);
    }

    [Fact]
    public void OnlyRenderedWindowsHideThePanelAndBackReusesTheSession()
    {
        int created = 0, hidden = 0, restored = 0;
        var window = new View();
        using var session = new FirewallSession(() => { created++; return window; },
            handle => { Assert.Equal(window.Handle, handle); hidden++; }, () => restored++);
        session.StartBackground();
        session.Open();
        session.Open();
        Assert.Equal(1, window.Shows);
        Assert.Equal(0, hidden);
        window.Render();
        window.Render();
        Assert.Equal(1, hidden);
        window.Back();
        Assert.False(window.IsVisible);
        Assert.False(session.Active);
        Assert.Equal(1, restored);
        session.StartBackground();
        Assert.Equal(1, window.Starts);
        Assert.Equal(0, window.Closes);
        window.Render();
        Assert.Equal(1, hidden);
        session.Open();
        Assert.True(window.IsVisible);
        Assert.Equal(2, hidden);
        Assert.Equal(1, created);
        window.Close();
        Assert.Equal(2, restored);
        Assert.False(session.Active);
        session.Open();
        Assert.Equal(2, created);
        Assert.Equal(2, hidden);
        window.Close();
        Assert.Equal(2, restored);
    }

    [Fact]
    public void FailedStartIsRetryableAndShutdownDoesNotReopenTheDashboard()
    {
        var window = new View { Fail = true };
        int hidden = 0, restored = 0;
        var session = new FirewallSession(() => window, _ => hidden++, () => restored++);
        Assert.Throws<InvalidOperationException>(session.Open);
        Assert.Equal(1, window.Closes);
        Assert.False(session.Active);
        Assert.Equal(0, hidden);
        window.Fail = false;
        session.Open();
        window.Render();
        Assert.Equal(1, hidden);
        session.Dispose();
        Assert.Equal(2, window.Closes);
        Assert.Equal(0, restored);
    }

    [Fact]
    public void SettingsAndTitleBarMatchInstallationWithoutStartingServerServices()
    {
        WorkflowUiTest.Run(() =>
        {
            LicenseContext original = LicenseManager.CurrentContext;
            try
            {
                LicenseManager.CurrentContext = new DesigntimeLicenseContext();
                using var dashboard = new MainGUI();
                WorkflowUiTest.Invoke(dashboard, "RefreshHologramMode");
                WorkflowUiTest.Invoke(dashboard, "RefreshFirewallMode");
                WorkflowUiTest.Invoke(dashboard, "RefreshFirewallMode");
                using var page = new GeneralSettingsPage();
                Assert.Single(page.Controls.Find("settingsCardFirewall", true));
                Assert.Empty(page.Controls.Find("importFirewall", true));
                var buttons = dashboard.Controls.Find("btnFirewall", true);
                if (FirewallPluginLoader.IsInstalled)
                {
                    var button = Assert.IsType<SynixButton>(Assert.Single(buttons));
                    Assert.Equal("Firewall", button.Text);
                    Assert.Equal("Synix Firewall", button.AccessibleName);
                    Assert.NotNull(button.Image);
                    Assert.True(button.TabStop);
                    Assert.Equal(0, button.FlatAppearance.BorderSize);
                    WorkflowUiTest.Invoke(dashboard, "ReportFirewallStatus", FirewallMonitorState.Live, 0);
                    Assert.EndsWith("●", button.Text);
                    Assert.Contains("background", button.AccessibleDescription);
                    WorkflowUiTest.Invoke(dashboard, "ReportFirewallStatus", FirewallMonitorState.Live, 3);
                    Assert.EndsWith("!", button.Text);
                    Assert.Contains("3", button.AccessibleDescription);
                    WorkflowUiTest.Invoke(dashboard, "ReportFirewallStatus", FirewallMonitorState.Paused, 0);
                    Assert.EndsWith("Ⅱ", button.Text);
                    foreach (var control in button.Parent!.Controls.OfType<Button>().Where(c => c != button))
                        Assert.False(button.Bounds.IntersectsWith(control.Bounds));
                    Assert.Single(page.Controls.Find("removeFirewall", true));
                    Assert.Single(page.Controls.Find("checkFirewallUpdates", true));
                }
                else
                {
                    Assert.Empty(buttons);
                    Assert.Single(page.Controls.Find("installFirewall", true));
                    Assert.Empty(page.Controls.Find("checkFirewallUpdates", true));
                }
                WorkflowUiTest.Invoke(dashboard, "DisposeFirewallMode");
                WorkflowUiTest.Invoke(dashboard, "DisposeHologramMode");
            }
            finally { LicenseManager.CurrentContext = original; }
        });
    }

    [Fact]
    public async Task FirewallPackageAcceptsOnlyTheMatchedArchiveAndCanBeRemoved()
    {
        Assert.DoesNotContain(typeof(FirewallPluginLoader).Assembly.GetReferencedAssemblies(),
            reference => reference.Name is "Synix.Firewall" or "MaxMind.Db" or "Microsoft.Diagnostics.Tracing.TraceEvent");
        var root = Directory.CreateTempSubdirectory("Synix-Firewall-Install-");
        try
        {
            var package = new SynixPluginPackage("firewall", "Synix.Firewall.files", root.FullName);
            Assert.Equal("https://synix.info/plugins/firewall/" + package.Build + ".zip", package.DownloadUri.AbsoluteUri);
            await Assert.ThrowsAsync<InvalidDataException>(() => package.InstallAsync(
                new MemoryStream([1, 2, 3]), package.DirectoryPath, CancellationToken.None));
            Assert.False(Directory.Exists(package.DirectoryPath));
            var local = Path.Combine(AppContext.BaseDirectory, "PluginPackages", "firewall.zip");
            if (!File.Exists(local)) return; // Public builds ship the pinned manifest only.
            using var stream = File.OpenRead(local);
            await package.InstallAsync(stream, package.DirectoryPath, CancellationToken.None);
            Assert.Equal(PluginInstallState.Installed, package.GetInstallState(FirewallPluginLoader.FileName));
            using (var verified = package.OpenVerified(package.DirectoryPath))
            {
                Assert.Contains("Synix.Firewall.dll", verified.Paths.Keys);
                Assert.Contains("MaxMind.Db.dll", verified.Paths.Keys);
                Assert.Contains("Microsoft.Diagnostics.Tracing.TraceEvent.dll", verified.Paths.Keys);
                Assert.DoesNotContain("Synix.PluginContracts.dll", verified.Paths.Keys);
            }
            package.Remove(currentBuildInUse: true);
            Assert.Equal(PluginInstallState.RemovalPending, package.GetInstallState(FirewallPluginLoader.FileName));
            package.FinishPendingRemoval();
            Assert.Equal(PluginInstallState.NotInstalled, package.GetInstallState(FirewallPluginLoader.FileName));
        }
        finally { root.Delete(true); }
    }

    private sealed class Plugin(View view) : IFirewallPlugin
    {
        public IFirewallWindow Create() => view;
        public int RunMonitor(string[] args) => throw new NotSupportedException();
        public int RunAdminSession(string[] args) => throw new NotSupportedException();
        public void VerifyLayout() => throw new NotSupportedException();
    }

    private sealed class View : IFirewallWindow
    {
        public event EventHandler? ContentRendered;
        public event EventHandler? Closed;
        public event EventHandler? RestoreRequested;
        public event Action<FirewallMonitorState, int>? MonitoringChanged;
        public IntPtr Handle => 123;
        public bool IsVisible { get; private set; }
        public bool Fail { get; set; }
        public bool FailMonitor { get; set; }
        public int Starts { get; private set; }
        public void StartMonitoring()
        {
            Starts++;
            if (FailMonitor) throw new InvalidOperationException();
        }
        public void Report(FirewallMonitorState state, int unread) => MonitoringChanged?.Invoke(state, unread);
        public int Shows { get; private set; }
        public int Closes { get; private set; }
        public void ShowModeless()
        {
            Shows++;
            if (Fail) throw new InvalidOperationException();
            IsVisible = true;
        }
        public void Render() => ContentRendered?.Invoke(this, EventArgs.Empty);
        public void Back() => RestoreRequested?.Invoke(this, EventArgs.Empty);
        public void Hide() => IsVisible = false;
        public void Close() { Closes++; Hide(); Closed?.Invoke(this, EventArgs.Empty); }
    }
}
