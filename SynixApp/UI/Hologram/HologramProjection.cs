// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Windows.Media.Media3D;
using W = System.Windows;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal static class HologramProjection
{
    // Returns DIPs; WPF applies the current monitor's physical pixel density.
    internal static bool TryProject(Point3D point, PerspectiveCamera camera, W.Size viewport, out W.Point projected)
    {
        projected = default;
        if (viewport.Width <= 0 || viewport.Height <= 0) return false;
        Vector3D forward = camera.LookDirection; forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection); right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward);
        Vector3D offset = point - camera.Position;
        double depth = Vector3D.DotProduct(offset, forward);
        if (depth <= camera.NearPlaneDistance) return false;
        double pixelsPerUnit = viewport.Width / (2 * depth * Math.Tan(camera.FieldOfView * Math.PI / 360));
        projected = new(viewport.Width / 2 + Vector3D.DotProduct(offset, right) * pixelsPerUnit,
            viewport.Height / 2 - Vector3D.DotProduct(offset, up) * pixelsPerUnit);
        return double.IsFinite(projected.X) && double.IsFinite(projected.Y);
    }
}
