// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using C = System.Windows.Controls;
using W = System.Windows;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

/// <summary>Supersamples live 3D geometry, including on transparent/software-rendered windows.</summary>
internal sealed class HologramSceneRenderer
{
    internal C.Viewport3D Viewport { get; } = new()
    {
        Camera = new PerspectiveCamera(new(0, 0, 4.2), new(0, 0, -4.2), new(0, 1, 0), 34)
    };
    private RenderTargetBitmap? _frame;
    private readonly C.Viewport3D _shell = new();
    internal ImageSource? ShellImage { get; private set; }
    private double _density;
    private double _shellDensity;
    internal bool IsNative { get; private set; }
    internal int PixelWidth => _frame?.PixelWidth ?? 0;

    internal HologramSceneRenderer()
    {
        _shell.Camera = Viewport.Camera;
        _shell.Children.Add(new ModelVisual3D { Content = HologramMeshes.Sphere() });
    }

    internal void AttachTo(C.Grid host)
    {
        if (IsNative) return;
        VisualTreeHelper.SetRootDpi(Viewport, VisualTreeHelper.GetDpi(host));
        host.Children.Add(Viewport);
        IsNative = true;
        UpdateNativeScale(VisualTreeHelper.GetDpi(host).DpiScaleX);
    }

    internal void UpdateNativeScale(double displayScale)
    {
        // On a live hardware-backed surface WPF maintains the high-resolution
        // cache on the GPU. Avoid a synchronous CPU bitmap readback each frame.
        double samples = Math.Clamp(displayScale * 1.5, 2, 6) / displayScale;
        if (Viewport.CacheMode is not BitmapCache cache || Math.Abs(cache.RenderAtScale - samples) > .001)
            Viewport.CacheMode = new BitmapCache(samples);
        RenderShell(Math.Clamp(displayScale * 1.5, 2, 6));
    }

    internal ImageSource Render(double displayScale)
    {
        // Render extra samples rather than enlarging a low-resolution scene. Reuse the
        // surface between frames; text and the glass shell remain native WPF vectors.
        double density = Math.Clamp(displayScale * 1.5, 2, 6);
        int pixels = (int)Math.Ceiling(272 * density);
        if (_frame == null || _frame.PixelWidth != pixels || _density != density)
        {
            _density = density;
            VisualTreeHelper.SetRootDpi(Viewport, new W.DpiScale(density, density));
            Viewport.Measure(new W.Size(272, 272));
            Viewport.Arrange(new W.Rect(0, 0, 272, 272));
            Viewport.UpdateLayout();
            _frame = new RenderTargetBitmap(pixels, pixels, 96 * density, 96 * density, PixelFormats.Pbgra32);
        }
        RenderShell(density);
        _frame.Clear();
        _frame.Render(Viewport);
        return _frame;
    }

    private void RenderShell(double density)
    {
        if (ShellImage != null && _shellDensity == density) return;
        _shellDensity = density;
        // The shell never changes geometry. Rasterize it once per DPI rather
        // than redrawing its hundreds of fine arc segments on every frame.
        VisualTreeHelper.SetRootDpi(_shell, new W.DpiScale(density, density));
        _shell.Measure(new W.Size(272, 272));
        _shell.Arrange(new W.Rect(0, 0, 272, 272));
        _shell.UpdateLayout();
        int pixels = (int)Math.Ceiling(272 * density);
        var shellImage = new RenderTargetBitmap(pixels, pixels, 96 * density, 96 * density, PixelFormats.Pbgra32);
        shellImage.Render(_shell);
        shellImage.Freeze();
        ShellImage = shellImage;
    }
}
