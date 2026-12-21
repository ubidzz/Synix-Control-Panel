// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;
using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
using M = System.Windows.Media;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

public partial class HologramWindow : W.Window
{
    private readonly HologramSession _session;
    private readonly HologramMotion _motion = new(Random.Shared.Next());
    private readonly Dictionary<string, HologramServerVisual> _folders = new(StringComparer.Ordinal);
    private readonly Dictionary<ServerPanelAction, C.Button> _buttons = new();
    private readonly HologramFrameClock _animation;
    private readonly DispatcherTimer _refresh = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _updatingPicker, _placing, _closed, _detailsLayout;
    private W.Point _anchor;
    private HologramPlacement? _placement;
    private double _lineReveal;
    private W.Point[] _linePoints = [];
    private string _pickerSignature = "";
    private readonly Dictionary<string, ServerPanelAction> _activeActions = new(StringComparer.Ordinal);
    private HwndSource? _source;
    private readonly HologramSceneRenderer _renderer = new();
    private readonly M.RotateTransform _spectrumRotation = new(0, .5, .5);
    private C.Viewport3D Viewport => _renderer.Viewport;
    private W.FrameworkElement SceneSurface => _renderer.IsNative ? SceneNativeHost : SceneImage;
    private double _sceneTime;

    internal event EventHandler? RestoreRequested;
    internal event EventHandler? SettingsRequested;
    internal HologramSession Session => _session;
    internal bool AnimationRunning => _animation.IsEnabled;
    internal int ScenePixelWidth => _renderer.PixelWidth;
    internal IReadOnlyCollection<FolderMotion> FolderPositions => _motion.Folders;

    // XAML Designer and the publish probe use an empty model, never live servers.
    public HologramWindow() : this(new EmptyServerPanelCommands()) { }

    internal HologramWindow(IServerPanelCommands commands)
    {
        _session = new(commands);
        _animation = new(AdvanceFrame);
        InitializeComponent();
        var spectrum = ((M.LinearGradientBrush)FindResource("SpectrumStroke")).Clone();
        spectrum.RelativeTransform = _spectrumRotation;
        foreach (var rim in Sphere.Children.OfType<W.Shapes.Ellipse>().Where(ellipse => ellipse.Stroke is M.LinearGradientBrush))
            rim.Stroke = spectrum;
        RegisterName(nameof(Viewport), Viewport);
        AllowsTransparency = !Properties.Settings.Default.HologramDarkBackground;
        if (!AllowsTransparency) Background = new M.SolidColorBrush(M.Color.FromRgb(8, 20, 34));
        Backdrop.Visibility = AllowsTransparency ? W.Visibility.Collapsed : W.Visibility.Visible;
        Title = HologramText.Get("Title");
        Viewport.Children.Add(new ModelVisual3D { Content = HologramMeshes.LightingAndCore() });
        foreach (ServerPanelAction action in Enum.GetValues<ServerPanelAction>())
        {
            C.Button button = new() { Content = HologramText.Get(action.ToString()), MinHeight = 35, Padding = new W.Thickness(4, 6, 4, 6) };
            button.Click += async (_, _) => await ExecuteAsync(action);
            C.ToolTipService.SetShowOnDisabled(button, true);
            _buttons[action] = button;
            ActionButtons.Children.Add(button);
        }
        Loaded += WindowLoaded;
        Closed += WindowClosed;
        IsVisibleChanged += (_, _) => UpdateTimers();
        StateChanged += (_, _) => UpdateTimers();
        PreviewKeyDown += WindowKeyDown;
        _refresh.Tick += (_, _) => RefreshView();
        ApplyText();
        RefreshView();
    }

    // Synix's explicit option controls animation. Windows' unrelated minimize/menu
    // animation preference must not silently freeze this live view.
    internal bool ReducedMotion => Properties.Settings.Default.HologramReducedMotion;
    private void WindowLoaded(object sender, W.RoutedEventArgs e)
    {
        if ((M.RenderCapability.Tier >> 16) >= 2) EnableHardwarePresentation();
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _source?.AddHook(WindowMessage);
        SystemEvents.SessionSwitch += SessionSwitch;
        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        Properties.Settings.Default.PropertyChanged += PreferencesChanged;
        LocalizationManager.LanguageChanged += LanguageChanged;
        Topmost = Properties.Settings.Default.HologramAlwaysOnTop;
        var screen = Screen.FromHandle(new WindowInteropHelper(this).Handle).WorkingArea;
        _anchor = new(screen.Right - 340 * Scale, screen.Top + 55 * Scale);
        string[] saved = Properties.Settings.Default.HologramPosition.Split(',');
        if (saved.Length == 2 && double.TryParse(saved[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
            double.TryParse(saved[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y) && double.IsFinite(x) && double.IsFinite(y)) _anchor = new(x, y);
        PlaceWindow();
        UpdateTimers();
        RestoreButton.Focus();
    }

    private double Scale => M.VisualTreeHelper.GetDpi(this).DpiScaleX;
    private void PlaceWindow()
    {
        if (!IsLoaded || _placing || _closed) return;
        _placing = true;
        try
        {
            var screen = Screen.FromPoint(new System.Drawing.Point((int)Math.Clamp(_anchor.X, int.MinValue, int.MaxValue), (int)Math.Clamp(_anchor.Y, int.MinValue, int.MaxValue))).WorkingArea;
            var work = new W.Rect(screen.X, screen.Y, screen.Width, screen.Height);
            _placement = HologramPlacement.Calculate(_anchor, work, Scale, _detailsLayout);
            ArrangeContent(_placement, Scale);
            var bounds = _placement.Bounds;
            _ = SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, (int)bounds.X, (int)bounds.Y,
                (int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height), 0x14); // no activation or z-order change
            _anchor = new(bounds.X + _placement.SceneOffset.X * Scale, bounds.Y);
            UpdateLayout();
            DrawConnections();
        }
        finally { _placing = false; }
    }

    internal void ArrangeContent(HologramPlacement placement, double scale)
    {
        _placement = placement;
        Width = placement.Bounds.Width / scale; Height = placement.Bounds.Height / scale;
        Backdrop.Width = Width; Backdrop.Height = Height;
        C.Canvas.SetLeft(Scene, placement.SceneOffset.X); C.Canvas.SetTop(Scene, placement.SceneOffset.Y);
        if (!placement.Card.IsEmpty)
        {
            C.Canvas.SetLeft(InfoCard, placement.Card.X); C.Canvas.SetTop(InfoCard, placement.Card.Y);
            InfoCard.Width = placement.Card.Width; InfoCard.MaxHeight = placement.Card.Height;
        }
        Root.Measure(new W.Size(Width, Height));
        Root.Arrange(new W.Rect(0, 0, Width, Height));
        Root.UpdateLayout();
        RenderScene();
        DrawConnections();
        Root.UpdateLayout();
    }

    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x02E0) Dispatcher.BeginInvoke(new Action(() =>
        {
            // Read the position after WPF accepts the new monitor's DPI. Reusing the old
            // anchor during a drag would pull the window back to its previous monitor.
            if (!_closed && GetWindowRect(hwnd, out NativeRect rect))
                _anchor = new(rect.Left + (_placement?.SceneOffset.X ?? 0) * Scale, rect.Top);
            PlaceWindow();
        }), DispatcherPriority.Loaded);
        return IntPtr.Zero;
    }

    private void ApplyText()
    {
        BrandLabel.Text = HologramText.Get("Brand");
        RestoreButton.Content = HologramText.Get("Restore");
        W.Automation.AutomationProperties.SetName(RestoreButton, HologramText.Get("Restore"));
        W.Automation.AutomationProperties.SetName(DragArea, HologramText.Get("Drag"));
        W.Automation.AutomationProperties.SetName(ServerPicker, HologramText.Get("Picker"));
        ServerPicker.ToolTip = HologramText.Get("Picker");
        W.Automation.AutomationProperties.SetName(SettingsButton, HologramText.Get("Settings"));
        W.Automation.AutomationProperties.SetName(DismissButton, HologramText.Get("Dismiss"));
        SettingsButton.ToolTip = HologramText.Get("Settings");
        DismissButton.ToolTip = HologramText.Get("Dismiss");
        PlayersCaption.Text = HologramText.Get("Players"); UptimeCaption.Text = HologramText.Get("Uptime");
        foreach (var (action, button) in _buttons) button.Content = HologramText.Get(action.ToString());
    }

    internal void RefreshView()
    {
        if (_closed) return;
        string? oldId = _session.SelectedId;
        _session.Refresh();
        _motion.Synchronize(_session.Servers.Select(server => server.Id));
        foreach (string id in _folders.Keys.Except(_session.Servers.Select(server => server.Id)).ToArray())
        { Viewport.Children.Remove(_folders[id].Visual); _folders.Remove(id); }
        HologramVisualStyle style = HologramAppearance.SelectedStyle;
        foreach (HologramServer server in _session.Servers)
            if (!_folders.TryGetValue(server.Id, out var existing) || existing.Style != style)
            {
                if (existing != null) Viewport.Children.Remove(existing.Visual);
                HologramServerVisual folder = new(style); _folders[server.Id] = folder; Viewport.Children.Add(folder.Visual);
            }
        string signature = string.Join("\n", _session.Servers.Select(server => server.Id + ":" + server.Name));
        if (signature != _pickerSignature)
        {
            _pickerSignature = signature;
            _updatingPicker = true;
            ServerPicker.ItemsSource = _session.Servers;
            ServerPicker.SelectedValue = _session.SelectedId;
            _updatingPicker = false;
        }
        HintLabel.Text = HologramText.Get(_session.Servers.Count == 0 ? "Empty" : style == HologramVisualStyle.MiniServers ? "MiniServerHint" : "Hint");
        if (oldId != _session.SelectedId) SelectServer(_session.SelectedId);
        UpdateCard();
        RenderFolders();
    }

    internal void SelectServer(string? id)
    {
        _session.Select(id);
        _motion.Select(_session.SelectedId, ReducedMotion);
        _updatingPicker = true; ServerPicker.SelectedValue = _session.SelectedId; _updatingPicker = false;
        if (_session.SelectedId != null) { _detailsLayout = true; PlaceWindow(); }
        else if (ReducedMotion) { _lineReveal = 0; _detailsLayout = false; PlaceWindow(); }
        UpdateCard(); RenderFolders();
    }

    private void UpdateCard()
    {
        HologramServer? selected = _session.Selected;
        InfoCard.Visibility = selected == null ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (selected == null) return;
        ServerNameLabel.Text = selected.Name; GameLabel.Text = selected.Game; StateLabel.Text = selected.State;
        PlayersValue.Text = selected.Players; UptimeValue.Text = selected.Uptime;
        bool pending = _session.IsPending(selected.Id);
        bool busy = selected.Busy || pending;
        StateLabel.Foreground = new M.SolidColorBrush(busy ? M.Color.FromRgb(255, 192, 106) : selected.Online ? M.Color.FromRgb(121, 255, 205) : M.Color.FromRgb(189, 216, 234));
        foreach (var (action, button) in _buttons)
        {
            ServerActionAvailability available = selected.Actions[action];
            button.IsEnabled = available.Enabled && !pending && !_session.Locked;
            button.ToolTip = pending ? HologramText.Get("Busy") : available.Reason;
            W.Automation.AutomationProperties.SetHelpText(button, available.Reason);
        }
        Progress.Visibility = busy && !ReducedMotion ? W.Visibility.Visible : W.Visibility.Collapsed;
        ServerPanelResult? result = _session.Result;
        ProgressLabel.Text = result?.Message ?? (busy && !string.IsNullOrEmpty(selected.Progress) ? selected.Progress :
            _activeActions.TryGetValue(selected.Id, out var activeAction) ? HologramText.Format("Working", HologramText.Get(activeAction.ToString())) : busy ? selected.State : "");
        ProgressLabel.Foreground = new M.SolidColorBrush(result is { Succeeded: false, Cancelled: false }
            ? M.Color.FromRgb(255, 154, 151) : M.Color.FromRgb(191, 218, 231));
    }

    private async Task ExecuteAsync(ServerPanelAction action)
    {
        if (_session.SelectedId is not { } id || _session.Locked || _session.IsPending(id)) return;
        _activeActions[id] = action;
        Topmost = false; // Existing confirmation dialogs must remain visible.
        Task operation = _session.RunAsync(action);
        RefreshView();
        try { await operation; }
        finally
        {
            _activeActions.Remove(id);
            if (!_closed) { Topmost = _activeActions.Count == 0 && Properties.Settings.Default.HologramAlwaysOnTop; RefreshView(); }
        }
    }

    private void RenderFolders()
    {
        Dictionary<string, HologramServer> servers = _session.Servers.ToDictionary(server => server.Id);
        foreach (FolderMotion motion in _motion.Folders)
            if (servers.TryGetValue(motion.Id, out var server)) _folders[motion.Id].Apply(motion, server.Online, server.Busy || _session.IsPending(server.Id), _sceneTime, ReducedMotion);
        // WPF does not depth-sort translucent models. Draw farther folders first.
        var order = _motion.Folders.OrderBy(folder => folder.Position.Z).Select(folder => _folders[folder.Id].Visual).ToArray();
        for (int index = 0; index < order.Length; index++)
            if (!ReferenceEquals(Viewport.Children[index + 1], order[index]))
            { Viewport.Children.Remove(order[index]); Viewport.Children.Insert(index + 1, order[index]); }
        RenderScene();
        DrawConnections();
    }

    private void RenderScene()
    {
        _spectrumRotation.Angle = _sceneTime * 5;
        CoreHalo.Opacity = .75 + .12 * Math.Sin(_sceneTime * .8);
        double scale = M.VisualTreeHelper.GetDpi(Root).DpiScaleX;
        if (_renderer.IsNative) _renderer.UpdateNativeScale(scale);
        else SceneImage.Source = _renderer.Render(scale);
        ShellImage.Source = _renderer.ShellImage;
    }

    internal void EnableHardwarePresentation()
    {
        SceneNativeHost.Visibility = W.Visibility.Visible;
        _renderer.AttachTo(SceneNativeHost);
        // Keep the fallback surface's size for projection but release its bitmap.
        SceneImage.Source = null;
        SceneImage.IsHitTestVisible = false;
    }

    private void DrawConnections()
    {
        if (_session.SelectedId is { } id && _folders.TryGetValue(id, out var folder) && _placement is { } placement && !placement.Card.IsEmpty)
        {
            Point3D anchor = folder.Visual.Transform.Transform(new Point3D(placement.Side == "left" ? -.46 : .46, 0, .24));
            if (Viewport.Camera is PerspectiveCamera camera && HologramProjection.TryProject(anchor, camera, Viewport.RenderSize, out W.Point point))
            {
                W.Point edge = SceneSurface.TranslatePoint(point, Root);
                W.Point center = Sphere.TranslatePoint(new W.Point(136, 136), Root);
                W.Rect card = placement.Card;
                W.Point end = placement.Side switch { "left" => new(card.Right, card.Top + 72), "below" => new(card.Left + card.Width / 2, card.Top), _ => new(card.Left, card.Top + 72) };
                W.Point elbow = placement.Side == "below" ? new(end.X, center.Y + 140) : new(center.X + (placement.Side == "left" ? -145 : 145), end.Y);
                _linePoints = [edge, elbow, end];
                bool busy = _session.Selected?.Busy == true || _session.IsPending(id);
                CoreLine.Points = new([center, edge]);
                CoreLine.Stroke = new M.SolidColorBrush(busy ? M.Color.FromRgb(255, 187, 82) : M.Color.FromRgb(104, 249, 205));
                CoreLine.Opacity = busy && !ReducedMotion ? .45 + .4 * (1 + Math.Sin(_clock.Elapsed.TotalSeconds * 5)) / 2 : .55;
            }
        }
        else CoreLine.Points.Clear();
        double reveal = ReducedMotion ? (_session.SelectedId != null ? 1 : 0) : _lineReveal;
        if (_linePoints.Length == 3 && reveal > 0)
        {
            double t = Math.Clamp(reveal, 0, 1) * 2;
            DetailLine.Points = t < 1 ? new([_linePoints[0], _linePoints[0] + (_linePoints[1] - _linePoints[0]) * t]) :
                new([_linePoints[0], _linePoints[1], _linePoints[1] + (_linePoints[2] - _linePoints[1]) * (t - 1)]);
        }
        else DetailLine.Points.Clear();
    }

    internal void AdvanceFrame(double delta)
    {
        if (ReducedMotion || _session.Locked || _closed) return;
        delta = Math.Clamp(delta, 0, .05);
        _sceneTime += delta;
        _motion.Step(delta, ReducedMotion);
        _lineReveal = Math.Clamp(_lineReveal + (_session.SelectedId != null ? 1 : -1) * delta / .3, 0, 1);
        if (_lineReveal == 0 && _session.SelectedId == null && _detailsLayout) { _detailsLayout = false; PlaceWindow(); }
        RenderFolders();
    }

    private void UpdateTimers()
    {
        if (_closed) return;
        _animation.Stop(); _refresh.Stop();
        if (!IsLoaded || !IsVisible || WindowState == W.WindowState.Minimized || _session.Locked) return;
        _refresh.Start(); if (!ReducedMotion) _animation.Start();
    }
    private void Dispatch(Action action) { if (!_closed && !Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(action); }
    private void PreferencesChanged(object? sender, PropertyChangedEventArgs e) => Dispatch(() =>
    {
        if (e.PropertyName == nameof(Properties.Settings.HologramObjectStyle)) { RefreshView(); return; }
        Topmost = _activeActions.Count == 0 && Properties.Settings.Default.HologramAlwaysOnTop;
        _motion.Select(_session.SelectedId, ReducedMotion);
        if (ReducedMotion && _session.SelectedId == null && _detailsLayout) { _detailsLayout = false; PlaceWindow(); }
        UpdateTimers(); UpdateCard(); RenderFolders();
    });
    private void LanguageChanged(object? sender, EventArgs e) => Dispatch(() => { ApplyText(); RefreshView(); });
    private void DisplaySettingsChanged(object? sender, EventArgs e) => Dispatch(PlaceWindow);
    private void SessionSwitch(object sender, SessionSwitchEventArgs e) => Dispatch(() =>
    {
        if (e.Reason == SessionSwitchReason.SessionLock) _session.Locked = true;
        else if (e.Reason == SessionSwitchReason.SessionUnlock) _session.Locked = false;
        UpdateTimers(); UpdateCard();
    });

    internal string? HitFolder(W.Point point)
    {
        string? id = null;
        M.VisualTreeHelper.HitTest(Viewport, null, hit =>
        {
            if (hit is RayMeshGeometry3DHitTestResult ray)
                foreach (var pair in _folders)
                    if (ReferenceEquals(pair.Value.Visual, ray.VisualHit)) { id = pair.Key; return M.HitTestResultBehavior.Stop; }
            return M.HitTestResultBehavior.Continue;
        }, new M.PointHitTestParameters(point));
        return id;
    }
    private void Viewport_MouseMove(object sender, I.MouseEventArgs e) { string? id = HitFolder(e.GetPosition(SceneSurface)); _motion.Hover(id); SceneSurface.Cursor = id == null ? I.Cursors.Arrow : I.Cursors.Hand; }
    private void Viewport_MouseLeave(object sender, I.MouseEventArgs e) => _motion.Hover(null);
    private void Viewport_MouseLeftButtonDown(object sender, I.MouseButtonEventArgs e) { if (HitFolder(e.GetPosition(SceneSurface)) is { } id) SelectServer(id); }
    private void ServerPicker_SelectionChanged(object sender, C.SelectionChangedEventArgs e) { if (!_updatingPicker) SelectServer(ServerPicker.SelectedValue as string); }
    private void Dismiss_Click(object sender, W.RoutedEventArgs e) => SelectServer(null);
    private void Restore_Click(object sender, W.RoutedEventArgs e) => RestoreRequested?.Invoke(this, EventArgs.Empty);
    private void Settings_Click(object sender, W.RoutedEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);
    private void WindowKeyDown(object sender, I.KeyEventArgs e)
    {
        if (e.Key == I.Key.F12) { RestoreRequested?.Invoke(this, EventArgs.Empty); e.Handled = true; }
        else if (e.Key == I.Key.Escape) { if (_session.SelectedId != null) SelectServer(null); else RestoreRequested?.Invoke(this, EventArgs.Empty); e.Handled = true; }
    }
    private void DragArea_MouseLeftButtonDown(object sender, I.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != I.MouseButton.Left) return;
        try { DragMove(); } catch (InvalidOperationException) { return; }
        if (GetWindowRect(new WindowInteropHelper(this).Handle, out NativeRect rect))
            _anchor = new(rect.Left + (_placement?.SceneOffset.X ?? 0) * Scale, rect.Top);
        PlaceWindow(); SavePosition();
    }
    private void SavePosition()
    {
        if (!IsLoaded) return;
        Properties.Settings.Default.HologramPosition = string.Create(CultureInfo.InvariantCulture, $"{_anchor.X},{_anchor.Y}");
        try { Properties.Settings.Default.Save(); } catch (System.Configuration.ConfigurationErrorsException exception) { ApplicationLogService.WriteSuppressedException(exception); }
    }
    private void WindowClosed(object? sender, EventArgs e)
    {
        SavePosition(); _closed = true; _animation.Dispose(); _refresh.Stop();
        SystemEvents.SessionSwitch -= SessionSwitch; SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        Properties.Settings.Default.PropertyChanged -= PreferencesChanged;
        LocalizationManager.LanguageChanged -= LanguageChanged;
        _source?.RemoveHook(WindowMessage);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    private sealed class EmptyServerPanelCommands : IServerPanelCommands
    {
        public IReadOnlyList<HologramServer> Snapshot() => [];
        public Task<ServerPanelResult> ExecuteAsync(string id, ServerPanelAction action) =>
            Task.FromResult(new ServerPanelResult(false, HologramText.Get("Removed")));
    }
}
