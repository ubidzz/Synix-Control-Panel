// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Runtime.ExceptionServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.Localization;
using Synix_Control_Panel.SynixApp.UI.Hologram;
using Synix_Control_Panel.SynixEngine;
using Xunit;
using W = System.Windows;
using C = System.Windows.Controls;

namespace Synix_Control_Panel.Tests;

public sealed class HologramTests
{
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

    [Fact]
    public async Task DuplicateConfiguredPaths_FailClosedBeforeAnyOperation()
    {
        GameServer one = new() { Game = "Minecraft", ServerName = "One", InstallPath = @"C:\fixture\same" };
        GameServer two = new() { Game = "Minecraft", ServerName = "Two", InstallPath = @"C:\fixture\same" };
        ServerPanelCommands commands = new(() => [one, two], () => null, () => false);
        HologramSession session = new(commands);
        session.Refresh();
        Assert.All(Assert.Single(session.Servers).Actions.Values, action => Assert.False(action.Enabled));
        ServerPanelResult result = await commands.ExecuteAsync(ServerActivityHistory.ServerKey(one), ServerPanelAction.Start);
        Assert.False(result.Succeeded);
        Assert.Equal(HologramText.Get("Removed"), result.Message);
    }

    [Theory]
    [InlineData("Start")]
    [InlineData("Stop")]
    [InlineData("Restart")]
    [InlineData("Update")]
    [InlineData("Backup")]
    [InlineData("Status")]
    public async Task SixActions_DispatchTheSelectedId_AndKeepFailureVisible(string name)
    {
        MockCommands mock = new();
        HologramSession session = new(mock);
        session.Refresh(); session.Select("two");
        await session.RunAsync(Enum.Parse<ServerPanelAction>(name));
        Assert.Equal(("two", Enum.Parse<ServerPanelAction>(name)), Assert.Single(mock.Calls));
        Assert.False(session.Result!.Succeeded);
        Assert.Equal("Fixture failure", session.Result.Message);
    }

    [Fact]
    public async Task DuplicateClicks_Lock_AndUnsupportedActions_DoNotDispatch()
    {
        MockCommands mock = new() { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        HologramSession session = new(mock);
        session.Refresh(); session.Select("one");
        Task running = session.RunAsync(ServerPanelAction.Start);
        await session.RunAsync(ServerPanelAction.Start);
        await session.RunAsync(ServerPanelAction.Backup);
        Assert.Single(mock.Calls);
        mock.Completion.SetResult(new(true, "Complete"));
        await running;
        session.Locked = true;
        await session.RunAsync(ServerPanelAction.Stop);
        Assert.Single(mock.Calls);
        session.Locked = false;
        mock.Rows[0] = mock.Rows[0] with { Actions = Enum.GetValues<ServerPanelAction>().ToDictionary(a => a, _ => new ServerActionAvailability(false, "Unavailable")) };
        session.Refresh();
        await session.RunAsync(ServerPanelAction.Start);
        Assert.Single(mock.Calls);
    }

    [Fact]
    public async Task FastSelection_DoesNotAttachAnOldResultToAnotherServer()
    {
        MockCommands mock = new() { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        HologramSession session = new(mock);
        session.Refresh(); session.Select("one");
        Task running = session.RunAsync(ServerPanelAction.Backup);
        session.Select("two");
        mock.Rows.Reverse();
        session.Refresh();
        mock.Completion.SetResult(new(false, "First server failed"));
        await running;
        Assert.Equal("two", session.SelectedId);
        Assert.Null(session.Result);
        session.Select("one");
        Assert.Equal("First server failed", session.Result!.Message);
        mock.Rows.RemoveAll(server => server.Id == "one");
        session.Refresh();
        Assert.Null(session.SelectedId);
        Assert.Null(session.Result);
    }

    [Fact]
    public void Motion_UsesTheVolumeWithStaggeredTiming_AndKeepsShellAndCoreClear()
    {
        HologramMotion motion = new(42);
        motion.Synchronize(Enumerable.Range(0, 30).Select(index => index.ToString()));
        Assert.True(motion.Folders.Select(folder => folder.Duration).Distinct().Count() > 20);
        Assert.True(motion.Folders.Max(folder => folder.Position.Z) - motion.Folders.Min(folder => folder.Position.Z) > 1);
        for (int tick = 0; tick < 900; tick++)
        {
            var previous = motion.Folders.ToDictionary(folder => folder.Id, folder => folder.Position);
            motion.Step(1d / 30, false);
            foreach (FolderMotion folder in motion.Folders)
            {
                Assert.InRange(((Vector3D)folder.Position).Length, HologramMotion.CoreClearance - 1e-9, HologramMotion.MaxCenterRadius + 1e-9);
                Assert.InRange((folder.Position - previous[folder.Id]).Length, 0, .08);
            }
        }
    }

    [Fact]
    public void MiniServerLights_BlinkOnlyWhenOnline_AndRespectReducedMotion()
    {
        RunSta(() =>
        {
            HologramServerVisual visual = new(HologramVisualStyle.MiniServers);
            FolderMotion motion = new() { Id = "one", Phase = .17, Position = new(.5, .3, .3) };
            visual.Apply(motion, false, false, 0);
            Color powerOff = visual.PowerLightColor;
            Color[] lampsOff = visual.GetActivityColors();
            visual.Apply(motion, false, true, 2);
            Assert.Equal(powerOff, visual.PowerLightColor);
            Assert.Equal(lampsOff, visual.GetActivityColors());
            var observed = new HashSet<Color>();
            for (int tick = 0; tick < 90; tick++)
            {
                visual.Apply(motion, true, false, tick / 30d);
                Assert.NotEqual(powerOff, visual.PowerLightColor);
                observed.Add(visual.GetActivityColors()[0]);
            }
            Assert.True(observed.Count > 1, "An online miniature server must blink its activity indicators.");
            visual.Apply(motion, true, false, 0, reducedMotion: true);
            Color[] steady = visual.GetActivityColors();
            Assert.All(steady, color => Assert.NotEqual(lampsOff[0], color));
            visual.Apply(motion, true, false, 1.7, reducedMotion: true);
            Assert.Equal(steady, visual.GetActivityColors());
            visual.Apply(motion, false, false, 2, reducedMotion: true);
            Assert.Equal(lampsOff, visual.GetActivityColors());
            Assert.Equal(powerOff, visual.PowerLightColor);
        });
    }

    [Fact]
    public void HologramSettings_OfferBothShapesAndRestoreSavedChoice()
    {
        WorkflowUiTest.Run(() =>
        {
            string before = Properties.Settings.Default.HologramObjectStyle;
            try
            {
                foreach (string saved in new[] { "MiniServers", "Folders", "invalid-setting" })
                {
                    Properties.Settings.Default.HologramObjectStyle = saved;
                    using SynixApp.UI.Settings.GeneralSettingsPage page = new();
                    var choice = Assert.IsAssignableFrom<System.Windows.Forms.ComboBox>(page.Controls.Find("hologramObjectStyle", true).Single());
                    Assert.Equal(2, choice.Items.Count);
                    Assert.Equal(System.Windows.Forms.ComboBoxStyle.DropDownList, choice.DropDownStyle);
                    Assert.Equal(HologramText.Get("ObjectStyle"), choice.AccessibleName);
                    var option = Assert.IsType<SynixApp.Localization.LocalizedOption>(choice.SelectedItem);
                    Assert.Equal(saved == "MiniServers" ? "MiniServers" : "Folders", option.Value);
                }
            }
            finally { Properties.Settings.Default.HologramObjectStyle = before; }
        });
    }

    [Theory]
    [InlineData(96, false)]
    [InlineData(192, true)]
    [InlineData(288, false)]
    public void SwitchingHologramShapes_PreservesSelectionPositionAndClickTarget(int dpi, bool native)
    {
        RunSta(() =>
        {
            string previousStyle = Properties.Settings.Default.HologramObjectStyle;
            bool previousMotion = Properties.Settings.Default.HologramReducedMotion;
            bool previousBackground = Properties.Settings.Default.HologramDarkBackground;
            HologramWindow? window = null;
            try
            {
                Properties.Settings.Default.HologramObjectStyle = "Folders";
                Properties.Settings.Default.HologramReducedMotion = true;
                Properties.Settings.Default.HologramDarkBackground = true;
                MockCommands commands = new();
                commands.Rows[0] = commands.Rows[0] with { Online = true, State = "Online" };
                window = new(commands);
                VisualTreeHelper.SetRootDpi((W.FrameworkElement)window.Content, new W.DpiScale(dpi / 96d, dpi / 96d));
                if (native) window.EnableHardwarePresentation();
                window.SelectServer("one");
                var placement = HologramPlacement.Calculate(new(0, 0), new(0, 0, 1920, 1080), 1, true);
                window.ArrangeContent(placement, 1);
                var positions = window.FolderPositions.Select(folder => folder.Position).ToArray();
                byte[] folders = Pixels(Capture(window, dpi));
                Properties.Settings.Default.HologramObjectStyle = "MiniServers";
                window.RefreshView();
                window.ArrangeContent(placement, 1);
                Assert.Equal("one", window.Session.SelectedId);
                Assert.Equal(positions, window.FolderPositions.Select(folder => folder.Position));
                var viewport = (C.Viewport3D)window.FindName("Viewport");
                Assert.True(HologramProjection.TryProject(HologramMotion.SelectedPosition, (PerspectiveCamera)viewport.Camera, viewport.RenderSize, out W.Point pick));
                Assert.Equal("one", window.HitFolder(pick));
                Assert.Equal(HologramText.Get("MiniServerHint"), ((C.TextBlock)window.FindName("HintLabel")).Text);
                var miniatureServers = Capture(window, dpi);
                Assert.True(folders.Zip(Pixels(miniatureServers)).Count(pair => pair.First != pair.Second) > 1000);
                string? output = Environment.GetEnvironmentVariable("SYNIX_HOLOGRAM_RENDER_DIR");
                if (!string.IsNullOrEmpty(output))
                {
                    Directory.CreateDirectory(output);
                    PngBitmapEncoder encoder = new(); encoder.Frames.Add(BitmapFrame.Create(miniatureServers));
                    using (var file = File.Create(Path.Combine(output, $"mini-servers-{dpi}dpi.png"))) encoder.Save(file);
                    if (dpi == 96)
                    {
                        window.SelectServer(null);
                        window.ArrangeContent(HologramPlacement.Calculate(new(0, 0), new(0, 0, 1920, 1080), 1, false), 1);
                        Properties.Settings.Default.HologramReducedMotion = false;
                        WriteMotionPreview(window, output, "mini-servers-motion.gif");
                        Properties.Settings.Default.HologramReducedMotion = true;
                        window.SelectServer("one");
                    }
                }
                Properties.Settings.Default.HologramObjectStyle = "Folders";
                window.RefreshView();
                Assert.Equal("one", window.Session.SelectedId);
                Assert.Equal("one", window.HitFolder(pick));
                Assert.Empty(commands.Calls);
            }
            finally
            {
                window?.Close();
                Properties.Settings.Default.HologramObjectStyle = previousStyle;
                Properties.Settings.Default.HologramReducedMotion = previousMotion;
                Properties.Settings.Default.HologramDarkBackground = previousBackground;
            }
        });
    }

    [Fact]
    public void TwoIdleFolders_KeepDriftingAndTurningAcrossWaypoints()
    {
        HologramMotion motion = new(42);
        motion.Synchronize(["one", "two"]);
        var paths = motion.Folders.ToDictionary(folder => folder.Id, _ => new List<Point3D>());
        var turns = motion.Folders.ToDictionary(folder => folder.Id, _ => new List<double>());
        for (int tick = 0; tick < 1800; tick++)
        {
            motion.Step(1d / 30, false);
            foreach (FolderMotion folder in motion.Folders)
            {
                paths[folder.Id].Add(folder.Position);
                turns[folder.Id].Add(folder.Facing);
            }
        }
        foreach (var (id, path) in paths)
        {
            Assert.True(path.Max(p => p.X) - path.Min(p => p.X) > .7);
            Assert.True(path.Max(p => p.Y) - path.Min(p => p.Y) > .7);
            Assert.True(path.Max(p => p.Z) - path.Min(p => p.Z) > .7);
            Assert.True(turns[id].Max() - turns[id].Min() > 40);
            // Every two-second segment travels visibly, including waypoint changes.
            for (int start = 60; start < path.Count - 60; start += 60)
                Assert.True(Enumerable.Range(start, 60).Sum(i => (path[i] - path[i - 1]).Length) > .15);
        }
    }

    [Fact]
    public void AnimationClock_TicksOnWinFormsMessageLoopWithoutAVisibleMainWindow()
    {
        RunSta(() =>
        {
            using System.Windows.Forms.ApplicationContext context = new();
            using System.Windows.Forms.Timer finish = new() { Interval = 800 };
            List<double> steps = [];
            using HologramFrameClock clock = new(steps.Add);
            finish.Tick += (_, _) => context.ExitThread();
            clock.Start(); finish.Start();
            System.Windows.Forms.Application.Run(context);
            finish.Stop(); clock.Stop();
            Assert.False(clock.IsEnabled);
            Assert.True(steps.Count >= 5, $"Only {steps.Count} native animation ticks occurred.");
            Assert.All(steps, delta => Assert.InRange(delta, .000001, .05));
        });
    }

    [Theory]
    [InlineData(96, false)]
    [InlineData(192, false)]
    [InlineData(96, true)]
    [InlineData(192, true)]
    public void AnimatedFrames_ChangePixelsAndPauseForReducedMotionAndLock(int dpi, bool native)
    {
        RunSta(() =>
        {
            bool previousMotion = Properties.Settings.Default.HologramReducedMotion;
            bool previousBackground = Properties.Settings.Default.HologramDarkBackground;
            HologramWindow? window = null;
            try
            {
                Properties.Settings.Default.HologramReducedMotion = false;
                Properties.Settings.Default.HologramDarkBackground = true;
                window = new(new MockCommands());
                var root = (W.FrameworkElement)window.Content;
                double density = dpi / 96d;
                VisualTreeHelper.SetRootDpi(root, new W.DpiScale(density, density));
                window.ArrangeContent(HologramPlacement.Calculate(new(0, 0), new(0, 0, 1920, 1080), 1, false), 1);
                if (native)
                {
                    window.EnableHardwarePresentation();
                    window.ArrangeContent(HologramPlacement.Calculate(new(0, 0), new(0, 0, 1920, 1080), 1, false), 1);
                    Assert.IsType<BitmapCache>(((C.Viewport3D)window.FindName("Viewport")).CacheMode);
                }
                Assert.True(window.ScenePixelWidth > 272 * density);
                byte[] before = Pixels(Capture(window, dpi));
                var start = window.FolderPositions.ToDictionary(folder => folder.Id, folder => folder.Position);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int frame = 0; frame < 45; frame++) window.AdvanceFrame(1d / 30);
                double milliseconds = watch.Elapsed.TotalMilliseconds / 45;
                byte[] after = Pixels(Capture(window, dpi));
                Assert.True(before.Zip(after).Count(pair => pair.First != pair.Second) > 2000);
                Assert.All(window.FolderPositions, folder => Assert.True((folder.Position - start[folder.Id]).Length > .03));
                var held = window.FolderPositions.Select(folder => folder.Position).ToArray();
                Properties.Settings.Default.HologramReducedMotion = true;
                window.AdvanceFrame(.05);
                Assert.Equal(held, window.FolderPositions.Select(folder => folder.Position));
                Assert.Equal(after, Pixels(Capture(window, dpi)));
                Properties.Settings.Default.HologramReducedMotion = false;
                window.Session.Locked = true;
                window.AdvanceFrame(.05);
                Assert.Equal(held, window.FolderPositions.Select(folder => folder.Position));
                Assert.Equal(after, Pixels(Capture(window, dpi)));
                window.Session.Locked = false;
                string? output = Environment.GetEnvironmentVariable("SYNIX_HOLOGRAM_RENDER_DIR");
                if (!string.IsNullOrEmpty(output))
                {
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Combine(output, $"render-{dpi}dpi-{(native ? "native" : "software")}.txt"), $"Two live folder meshes: {milliseconds:F2} ms per UI frame update ({(native ? "asynchronous native presentation" : "synchronous software raster")}); {window.ScenePixelWidth} fallback scene pixels.\n");
                    PngBitmapEncoder snapshot = new();
                    snapshot.Frames.Add(BitmapFrame.Create(Capture(window, dpi)));
                    using (var image = File.Create(Path.Combine(output, $"floating-{dpi}dpi-{(native ? "native" : "software")}.png"))) snapshot.Save(image);
                    if (dpi == 96 && !native) WriteMotionPreview(window, output);
                }
                // Ray selection uses the same camera even though its image is supersampled.
                Properties.Settings.Default.HologramReducedMotion = true;
                window.SelectServer("one");
                var viewport = (C.Viewport3D)window.FindName("Viewport");
                Assert.True(HologramProjection.TryProject(HologramMotion.SelectedPosition, (PerspectiveCamera)viewport.Camera, viewport.RenderSize, out W.Point pick));
                Assert.Equal("one", window.HitFolder(pick));
            }
            finally
            {
                window?.Close();
                Properties.Settings.Default.HologramReducedMotion = previousMotion;
                Properties.Settings.Default.HologramDarkBackground = previousBackground;
            }
        });
    }

    [Fact]
    public void AntipodalWaypoints_CurveAroundCoreWithoutJumping()
    {
        Point3D from = new(-.8, 0, 0), to = new(.8, 0, 0), previous = from;
        for (int step = 1; step <= 100; step++)
        {
            Point3D next = HologramMotion.Interpolate(from, to, step / 100d);
            Assert.InRange((next - previous).Length, 0, .03);
            Assert.InRange(((Vector3D)next).Length, .7999, .8001);
            previous = next;
        }
        Assert.InRange((previous - to).Length, 0, 1e-9);
    }

    [Fact]
    public void SelectionSettlesWithin420ms_HoverAndReducedMotionHoldStill()
    {
        HologramMotion motion = new(42);
        motion.Synchronize(["one", "two"]);
        var first = motion.Folders.Single(folder => folder.Id == "one");
        var second = motion.Folders.Single(folder => folder.Id == "two");
        Point3D original = second.Position;
        motion.Hover("two"); motion.Select("one", false);
        for (int tick = 0; tick < 14; tick++) motion.Step(.03, false);
        Assert.InRange((first.Position - HologramMotion.SelectedPosition).Length, 0, 1e-9);
        Assert.Equal(0, first.Facing, 8);
        Assert.Equal(original, second.Position);
        motion.Select(null, false);
        Point3D held = first.Position;
        motion.Step(5, true);
        Assert.Equal(held, first.Position);
        motion.Select("two", false);
        motion.Select("two", true);
        Assert.Equal(HologramMotion.SelectedPosition, second.Position);
        motion.Synchronize(["two", "one"]);
        Assert.Same(second, motion.Folders.Single(folder => folder.Id == "two"));
    }

    [Theory]
    [InlineData(100, 1, "right")]
    [InlineData(1400, 1, "left")]
    [InlineData(100, 1.5, "right")]
    [InlineData(1300, 1.5, "left")]
    public void Placement_OpensCardWithoutMovingSphere(double x, double scale, string side)
    {
        W.Rect work = new(0, 0, 1920, 1080);
        var closed = HologramPlacement.Calculate(new(x, 100), work, scale, false);
        var open = HologramPlacement.Calculate(new(x, 100), work, scale, true);
        Assert.Equal(side, open.Side);
        Assert.Equal(closed.Bounds.Left, open.Bounds.Left + open.SceneOffset.X * scale, 6);
        Assert.Equal(closed.Bounds.Top, open.Bounds.Top, 6);
        Assert.True(work.Contains(open.Bounds));
    }

    [Fact]
    public void Placement_FitsBelowAndClampsRemovedOrNegativeMonitors()
    {
        var below = HologramPlacement.Calculate(new(0, 0), new(0, 0, 520, 900), 1, true);
        Assert.Equal("below", below.Side);
        Assert.Equal(0, below.Bounds.Top);
        Assert.True(new W.Rect(0, 0, 520, 900).Contains(below.Bounds));
        W.Rect leftMonitor = new(-2560, -200, 2560, 1440);
        var clamped = HologramPlacement.Calculate(new(12000, 9000), leftMonitor, 2, true);
        Assert.True(leftMonitor.Contains(clamped.Bounds));
        Assert.True(clamped.Card.Bottom <= clamped.Bounds.Height / 2);
    }

    [Fact]
    public void PerspectiveProjection_KeepsAnchorsAligned_AndMakesNearFoldersLarger()
    {
        PerspectiveCamera camera = new(new(0, 0, 4.2), new(0, 0, -4.2), new(0, 1, 0), 34);
        Assert.True(HologramProjection.TryProject(new(0, 0, 0), camera, new(272, 272), out var center));
        Assert.Equal(new W.Point(136, 136), center);
        Assert.True(HologramProjection.TryProject(new(.3, .3, .8), camera, new(272, 272), out var near));
        Assert.True(HologramProjection.TryProject(new(.3, .3, -.8), camera, new(272, 272), out var far));
        Assert.True(near.X > far.X && near.Y < far.Y);
        Assert.Equal(5d / 3.4, (near.X - center.X) / (far.X - center.X), 8);
        Assert.True(HologramProjection.TryProject(new(.3, .3, .8), camera, new(544, 544), out var doubled));
        Assert.Equal(near.X * 2, doubled.X, 8);
        Assert.Equal(near.Y * 2, doubled.Y, 8);
        Assert.False(HologramProjection.TryProject(new(0, 0, 5), camera, new(272, 272), out _));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    [InlineData(288)]
    public void Xaml_LoadsAndRendersActualMeshAndControls_WithoutShowingAWindow(int dpi)
    {
        RunSta(() =>
        {
            bool previousMotion = Properties.Settings.Default.HologramReducedMotion;
            bool previousBackground = Properties.Settings.Default.HologramDarkBackground;
            try
            {
                Properties.Settings.Default.HologramReducedMotion = true;
                foreach (bool dark in new[] { false, true })
                {
                    Properties.Settings.Default.HologramDarkBackground = dark;
                    MockCommands commands = new();
                    commands.Rows.AddRange(Enumerable.Range(3, 5).Select(i => MockCommands.Row(i.ToString(), "Server " + i)));
                    HologramWindow window = new(commands);
                    double density = dpi / 96d;
                    // An unshown Window has no visual children yet: set the off-screen
                    // content root's DPI, just as its native presentation source would.
                    VisualTreeHelper.SetRootDpi((W.FrameworkElement)window.Content, new W.DpiScale(density, density));
                    Assert.Equal(density, VisualTreeHelper.GetDpi((W.FrameworkElement)window.Content).DpiScaleX);
                    window.SelectServer("two");
                    window.ArrangeContent(HologramPlacement.Calculate(new(100, 100), new(0, 0, 1920, 1080), 1, true), 1);
                    Assert.False(window.AnimationRunning);
                    var actions = (System.Windows.Controls.Primitives.UniformGrid)window.FindName("ActionButtons");
                    Assert.Equal(6, actions.Children.Count);
                    Assert.All(actions.Children.Cast<C.Button>(), button => Assert.True(button.IsEnabled));
                    Assert.Equal("Enshrouded test", ((C.TextBlock)window.FindName("ServerNameLabel")).Text);
                    Assert.Equal(3, ((System.Windows.Shapes.Polyline)window.FindName("DetailLine")).Points.Count);
                    var viewport = (C.Viewport3D)window.FindName("Viewport");
                    Assert.IsType<PerspectiveCamera>(viewport.Camera);
                    Assert.Equal(commands.Rows.Count + 1, viewport.Children.Count);
                    Assert.True(window.ScenePixelWidth > 272 * density);
                    var folderModel = (Model3DGroup)((ModelVisual3D)viewport.Children[1]).Content;
                    Assert.True(folderModel.Children.Cast<GeometryModel3D>().Sum(model => ((MeshGeometry3D)model.Geometry).TriangleIndices.Count) > 100);
                    var picker = (C.ComboBox)window.FindName("ServerPicker");
                    Assert.Equal("Enshrouded test", ((HologramServer)picker.SelectedItem).Name);
                    Assert.Contains(VisualDescendants(picker).OfType<C.TextBlock>(), text => text.Text == "Enshrouded test");
                    var root = (W.FrameworkElement)window.Content;
                    RenderTargetBitmap bitmap = new((int)(window.Width * density), (int)(window.Height * density), dpi, dpi, PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
                    bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                    Assert.True(pixels.Where((_, index) => index % 4 == 3).Count(alpha => alpha > 0) > 30000 * density * density);
                    // The transparent corners remain alpha-zero; native mouse pass-through still needs a desktop check.
                    Assert.Equal(dark ? 255 : 0, pixels[((int)(45 * density) * bitmap.PixelWidth + (int)density) * 4 + 3]);
                    string? output = Environment.GetEnvironmentVariable("SYNIX_HOLOGRAM_RENDER_DIR");
                    if (!string.IsNullOrEmpty(output))
                    {
                        Directory.CreateDirectory(output);
                        PngBitmapEncoder encoder = new(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using FileStream file = File.Create(Path.Combine(output, $"hologram-{(dark ? "dark" : "transparent")}-{dpi}dpi.png"));
                        encoder.Save(file);
                    }
                    window.Close();
                }
            }
            finally
            {
                Properties.Settings.Default.HologramReducedMotion = previousMotion;
                Properties.Settings.Default.HologramDarkBackground = previousBackground;
            }
        });
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        Thread thread = new(() => { try { action(); } catch (Exception exception) { error = exception; } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "STA render timed out.");
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static IEnumerable<W.DependencyObject> VisualDescendants(W.DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var nested in VisualDescendants(child)) yield return nested;
        }
    }

    private static RenderTargetBitmap Capture(HologramWindow window, int dpi)
    {
        double density = dpi / 96d;
        RenderTargetBitmap bitmap = new((int)(window.Width * density), (int)(window.Height * density), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render((W.FrameworkElement)window.Content);
        return bitmap;
    }

    private static byte[] Pixels(BitmapSource bitmap)
    {
        byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return pixels;
    }

    private static void WriteMotionPreview(HologramWindow window, string output, string fileName = "hologram-rgb-motion.gif")
    {
        GifBitmapEncoder animation = new();
        for (int frame = 0; frame < 60; frame++)
        {
            for (int step = 0; step < 3; step++) window.AdvanceFrame(1d / 30);
            animation.Frames.Add(BitmapFrame.Create(Capture(window, 144)));
        }
        using MemoryStream encoded = new();
        animation.Save(encoded);
        encoded.Position = 0;
        using BinaryReader reader = new(encoded);
        using BinaryWriter writer = new(File.Create(Path.Combine(output, fileName)));
        byte[] header = reader.ReadBytes(13);
        writer.Write(header);
        if ((header[10] & 128) != 0) writer.Write(reader.ReadBytes(3 << ((header[10] & 7) + 1)));
        // WPF's GIF encoder drops frame timing metadata. Add standard GIF control
        // blocks so this optional UI preview plays at 10 fps and repeats.
        writer.Write(new byte[] { 0x21, 0xff, 11 });
        writer.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
        writer.Write(new byte[] { 3, 1, 0, 0, 0 });
        while (encoded.Position < encoded.Length)
        {
            byte marker = reader.ReadByte();
            if (marker == 0x3b) { writer.Write(marker); break; }
            if (marker == 0x21)
            {
                byte extension = reader.ReadByte();
                bool keep = extension != 0xf9;
                if (keep) { writer.Write(marker); writer.Write(extension); }
                CopyGifBlocks(reader, writer, keep);
            }
            else if (marker == 0x2c)
            {
                writer.Write(new byte[] { 0x21, 0xf9, 4, 4, 10, 0, 0, 0 });
                writer.Write(marker);
                byte[] descriptor = reader.ReadBytes(9);
                writer.Write(descriptor);
                if ((descriptor[8] & 128) != 0) writer.Write(reader.ReadBytes(3 << ((descriptor[8] & 7) + 1)));
                writer.Write(reader.ReadByte());
                CopyGifBlocks(reader, writer, true);
            }
            else throw new InvalidDataException("Unexpected GIF block in the UI preview.");
        }
    }

    private static void CopyGifBlocks(BinaryReader reader, BinaryWriter writer, bool keep)
    {
        byte size;
        do
        {
            size = reader.ReadByte();
            byte[] block = reader.ReadBytes(size);
            if (keep) { writer.Write(size); writer.Write(block); }
        } while (size != 0);
    }

    private sealed class MockCommands : IServerPanelCommands
    {
        internal List<HologramServer> Rows { get; } = [Row("one", "Minecraft test"), Row("two", "Enshrouded test")];
        internal List<(string Id, ServerPanelAction Action)> Calls { get; } = [];
        internal TaskCompletionSource<ServerPanelResult>? Completion { get; init; }
        public IReadOnlyList<HologramServer> Snapshot() => Rows.ToArray();
        public Task<ServerPanelResult> ExecuteAsync(string id, ServerPanelAction action)
        {
            Calls.Add((id, action));
            return Completion?.Task ?? Task.FromResult(new ServerPanelResult(false, "Fixture failure"));
        }
        internal static HologramServer Row(string id, string name) => new(id, name, "Dedicated server", "Stopped", "Unavailable", "Unavailable", false, false,
            Enum.GetValues<ServerPanelAction>().ToDictionary(action => action, _ => new ServerActionAvailability(true)));
    }
}
