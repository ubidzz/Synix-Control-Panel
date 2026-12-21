// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Windows.Media.Media3D;
using M = System.Windows.Media;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal sealed class HologramServerVisual
{
    internal ModelVisual3D Visual { get; } = new();
    internal HologramVisualStyle Style { get; }
    internal M.LinearGradientBrush Face { get; } = new(
        new M.GradientStopCollection
        {
            new(M.Color.FromArgb(220, 177, 245, 255), 0),
            new(M.Color.FromArgb(185, 32, 174, 224), .24),
            new(M.Color.FromArgb(155, 83, 48, 185), .74),
            new(M.Color.FromArgb(200, 219, 80, 207), 1)
        }, new System.Windows.Point(0, 0), new System.Windows.Point(.8, 1));
    internal M.LinearGradientBrush Edge { get; } = new(
        new M.GradientStopCollection
        {
            new(M.Color.FromRgb(120, 255, 219), 0), new(M.Color.FromRgb(117, 213, 255), .4),
            new(M.Color.FromRgb(209, 149, 255), .7), new(M.Color.FromRgb(255, 134, 214), 1)
        }, new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
    private readonly M.SolidColorBrush _status = new(M.Color.FromRgb(90, 208, 255));
    private static readonly M.Color LampOff = M.Color.FromRgb(12, 28, 35);
    private readonly M.SolidColorBrush[] _activity = [new(LampOff), new(LampOff), new(LampOff)];
    internal M.Color PowerLightColor => _status.Color;
    internal M.Color[] GetActivityColors() => _activity.Select(light => light.Color).ToArray();
    private readonly AxisAngleRotation3D _rotation = new(new(0, 1, 0), 0);
    private readonly AxisAngleRotation3D _pitch = new(new(1, 0, 0), 20);
    private readonly AxisAngleRotation3D _roll = new(new(0, 0, 1), 0);
    private readonly TranslateTransform3D _position = new();
    internal HologramServerVisual(HologramVisualStyle style = HologramVisualStyle.Folders)
    {
        Style = style;
        MaterialGroup face = new();
        face.Children.Add(new DiffuseMaterial(Face));
        face.Children.Add(new SpecularMaterial(new M.SolidColorBrush(M.Color.FromArgb(195, 224, 250, 255)), 45));
        face.Children.Add(new EmissiveMaterial(Face) { Color = M.Color.FromArgb(70, 255, 255, 255) });
        Material edge = new EmissiveMaterial(Edge);
        Material side = new DiffuseMaterial(new M.SolidColorBrush(M.Color.FromArgb(215, 25, 62, 115)));
        Model3DGroup group = style == HologramVisualStyle.MiniServers ? CreateMiniServer(edge) : CreateFolder(face, edge, side);
        Transform3DGroup transform = new();
        transform.Children.Add(new ScaleTransform3D(.42, .42, .42));
        transform.Children.Add(new RotateTransform3D(_pitch));
        transform.Children.Add(new RotateTransform3D(_rotation));
        transform.Children.Add(new RotateTransform3D(_roll));
        transform.Children.Add(_position);
        Visual.Transform = transform;
        Visual.Content = HologramMeshes.CombineMaterials(group);
    }

    private Model3DGroup CreateFolder(Material face, Material edge, Material side)
    {
        Model3DGroup group = new();
        // An extruded tabbed back, open front, bottom and side walls: this is a folder, not a cube billboard.
        Point3D[] back = [new(-.42, -.27, -.09), new(.42, -.27, -.09), new(.42, .18, -.09),
            new(-.03, .18, -.09), new(-.10, .30, -.09), new(-.42, .30, -.09)];
        HologramMeshes.Extrude(group, back, .07, face, edge, side);
        Point3D[] front = [new(-.42, -.27, .09), new(.42, -.27, .09), new(.46, .12, .24), new(-.46, .12, .24)];
        HologramMeshes.Polygon(group, [back[0], back[1], front[1], front[0]], side);
        HologramMeshes.Polygon(group, [back[0], front[0], front[3], new(-.42, .12, -.09)], side);
        HologramMeshes.Polygon(group, [back[1], new(.42, .12, -.09), front[2], front[1]], side);
        // Inner leaves and the slanted open lip make the volume readable at compact sizes.
        Material paper = new DiffuseMaterial(new M.SolidColorBrush(M.Color.FromArgb(100, 142, 212, 246)));
        for (int page = 0; page < 3; page++)
        {
            double z = -.025 + page * .045, top = .13 - page * .025;
            HologramMeshes.Polygon(group, [new(-.35, -.22, z), new(.35, -.22, z), new(.35, top, z), new(-.35, top, z)],
                paper);
            HologramMeshes.Tube(group, new(-.35, top, z), new(.35, top, z), .003, edge);
        }
        HologramMeshes.Extrude(group, front, .045, face, edge, side);
        HologramMeshes.Tube(group, new(-.31, -.20, .12), new(.31, -.20, .12), .008, new EmissiveMaterial(_status));
        return group;
    }

    private Model3DGroup CreateMiniServer(Material edge)
    {
        Model3DGroup group = new();
        MaterialGroup metal = new();
        metal.Children.Add(new DiffuseMaterial(new M.LinearGradientBrush(M.Color.FromRgb(90, 123, 148), M.Color.FromRgb(23, 40, 62), 65)));
        metal.Children.Add(new SpecularMaterial(new M.SolidColorBrush(M.Color.FromRgb(178, 209, 229)), 55));
        Material side = new DiffuseMaterial(new M.SolidColorBrush(M.Color.FromRgb(37, 64, 92)));
        Material bay = new DiffuseMaterial(new M.SolidColorBrush(M.Color.FromRgb(17, 33, 49)));
        Material vent = new DiffuseMaterial(new M.SolidColorBrush(M.Color.FromRgb(3, 10, 18)));
        Material trim = new DiffuseMaterial(new M.SolidColorBrush(M.Color.FromRgb(118, 157, 178)));
        // A beveled enclosure with visible depth, three removable drive bays,
        // ventilation slots, handles, and separate power/activity indicators.
        Point3D[] face = [new(-.36, -.40, .16), new(.36, -.40, .16), new(.41, -.35, .16),
            new(.41, .35, .16), new(.36, .40, .16), new(-.36, .40, .16), new(-.41, .35, .16), new(-.41, -.35, .16)];
        HologramMeshes.Extrude(group, face, .35, metal, edge, side);
        for (int row = 0; row < 3; row++)
        {
            double y = .16 - row * .185;
            HologramMeshes.Polygon(group, [new(-.35, y - .071, .177), new(.35, y - .071, .177),
                new(.35, y + .071, .177), new(-.35, y + .071, .177)], bay);
            HologramMeshes.Tube(group, new(-.32, y - .060, .185), new(.32, y - .060, .185), .007, trim);
            for (int slot = 0; slot < 6; slot++)
            {
                double x = -.29 + slot * .065;
                HologramMeshes.Polygon(group, [new(x, y - .037, .183), new(x + .031, y - .037, .183),
                    new(x + .031, y + .037, .183), new(x, y + .037, .183)], vent);
            }
            HologramMeshes.Tube(group, new(.18, y - .035, .188), new(.18, y + .035, .188), .012, trim);
            AddLamp(group, .285, y, .194, .025, _activity[row]);
        }
        HologramMeshes.Tube(group, new(-.31, .315, .174), new(.08, .315, .174), .009, edge);
        AddLamp(group, .285, .315, .194, .030, _status);
        return group;
    }

    private static void AddLamp(Model3DGroup group, double x, double y, double z, double radius, M.Brush color)
    {
        Point3D[] circle = Enumerable.Range(0, 16).Select(index => new Point3D(
            x + radius * Math.Cos(index * Math.Tau / 16), y + radius * Math.Sin(index * Math.Tau / 16), z)).ToArray();
        HologramMeshes.Polygon(group, circle, new EmissiveMaterial(color));
    }

    internal void Apply(FolderMotion motion, bool online, bool busy, double seconds = 0, bool reducedMotion = false)
    {
        _position.OffsetX = motion.Position.X; _position.OffsetY = motion.Position.Y; _position.OffsetZ = motion.Position.Z;
        _rotation.Angle = motion.Facing;
        _pitch.Angle = motion.Pitch; _roll.Angle = motion.Roll;
        double depth = .55 + .45 * (motion.Position.Z + 1) / 2;
        double hue = .48 + motion.Phase / Math.Tau * .3 + seconds / 70;
        Face.GradientStops[1].Color = HologramMeshes.Rgb(hue, 185);
        Face.GradientStops[2].Color = HologramMeshes.Rgb(hue + .22, 155);
        Face.GradientStops[3].Color = HologramMeshes.Rgb(hue + .38, 200);
        for (int index = 0; index < Edge.GradientStops.Count; index++)
            Edge.GradientStops[index].Color = HologramMeshes.Rgb(hue + index * .14, 255, .42);
        if (Style == HologramVisualStyle.MiniServers)
        {
            _status.Color = online ? M.Color.FromRgb(93, 255, 184) : LampOff;
            for (int index = 0; index < _activity.Length; index++)
            {
                // Decorative activity driven by confirmed online status, not disk/network measurements.
                double phase = (seconds + motion.Phase + index * .37) % (1.5 + index * .31);
                bool lit = online && (reducedMotion || phase < .13 || phase is > .37 and < .50);
                _activity[index].Color = lit ? M.Color.FromRgb(128, 255, 148) : LampOff;
            }
        }
        else _status.Color = busy ? M.Color.FromRgb(255, 187, 82) : online ? M.Color.FromRgb(93, 255, 184) : M.Color.FromRgb(80, 207, 255);
        Edge.Opacity = motion.Selected || motion.Hovered ? 1 : depth;
        Face.Opacity = motion.Selected ? 1 : depth;
    }
}

internal static class HologramMeshes
{
    // A folder has many small bevels and edges. Batch their static geometry by
    // material so animation changes a few meshes rather than dozens of draw calls.
    internal static Model3DGroup CombineMaterials(Model3DGroup source)
    {
        Model3DGroup result = new();
        foreach (var surfaces in source.Children.Cast<GeometryModel3D>().GroupBy(model => (model.Material, model.BackMaterial)))
        {
            MeshGeometry3D combined = new();
            foreach (GeometryModel3D surface in surfaces)
            {
                var mesh = (MeshGeometry3D)surface.Geometry;
                int offset = combined.Positions.Count;
                foreach (var point in mesh.Positions) combined.Positions.Add(point);
                foreach (var normal in mesh.Normals) combined.Normals.Add(normal);
                foreach (var uv in mesh.TextureCoordinates) combined.TextureCoordinates.Add(uv);
                foreach (int index in mesh.TriangleIndices) combined.TriangleIndices.Add(offset + index);
            }
            combined.Freeze();
            result.Children.Add(new GeometryModel3D(combined, surfaces.Key.Material) { BackMaterial = surfaces.Key.BackMaterial });
        }
        return result;
    }

    internal static M.Color Rgb(double hue, byte alpha = 255, double saturation = .72)
    {
        double h = (hue - Math.Floor(hue)) * 6;
        double x = 1 - Math.Abs(h % 2 - 1), low = 1 - saturation;
        var (r, g, b) = (int)h switch
        {
            0 => (1d, x, 0d), 1 => (x, 1d, 0d), 2 => (0d, 1d, x),
            3 => (0d, x, 1d), 4 => (x, 0d, 1d), _ => (1d, 0d, x)
        };
        return M.Color.FromArgb(alpha, (byte)((low + r * saturation) * 255),
            (byte)((low + g * saturation) * 255), (byte)((low + b * saturation) * 255));
    }

    internal static Model3DGroup Sphere()
    {
        Model3DGroup group = new();
        for (int plane = 1; plane <= 3; plane++)
        {
            List<Point3D> points = [];
            for (int i = 0; i <= 160; i++)
            {
                double angle = i * Math.PI * 2 / 160, r = HologramMotion.ShellRadius * .96;
                double x = Math.Cos(angle) * r, y = Math.Sin(angle) * r;
                double tilt = plane * Math.PI / 5;
                double yaw = plane * .6;
                points.Add(new(x * Math.Cos(yaw) + y * Math.Sin(tilt) * Math.Sin(yaw),
                    y * Math.Cos(tilt), -x * Math.Sin(yaw) + y * Math.Sin(tilt) * Math.Cos(yaw)));
            }
            // Separate the rear and front arc brightness to make the sphere's depth readable.
            MeshGeometry3D front = new(), rear = new();
            for (int i = 1; i < points.Count; i++)
                AppendTube(points[i].Z >= 0 ? front : rear, points[i - 1], points[i], .004);
            front.Freeze(); rear.Freeze();
            group.Children.Add(new GeometryModel3D(rear, new EmissiveMaterial(new M.SolidColorBrush(Rgb(.40 + plane * .16, 36)))));
            group.Children.Add(new GeometryModel3D(front, new EmissiveMaterial(new M.SolidColorBrush(Rgb(.40 + plane * .16, 110)))));
        }
        group.Freeze();
        return group;
    }

    internal static Model3DGroup LightingAndCore()
    {
        Model3DGroup group = new();
        group.Children.Add(new AmbientLight(M.Color.FromRgb(65, 86, 110)));
        group.Children.Add(new DirectionalLight(M.Color.FromRgb(205, 238, 255), new(2, -3, -4)));
        group.Children.Add(new DirectionalLight(M.Color.FromRgb(64, 102, 165), new(-3, 1, -2)));
        group.Children.Add(new PointLight(M.Color.FromRgb(36, 142, 116), new(0, 0, .5)) { Range = 3, QuadraticAttenuation = .8 });
        MaterialGroup core = new();
        core.Children.Add(new DiffuseMaterial(new M.SolidColorBrush(M.Color.FromRgb(22, 180, 151))));
        core.Children.Add(new EmissiveMaterial(new M.SolidColorBrush(M.Color.FromArgb(90, 40, 209, 160))));
        core.Children.Add(new SpecularMaterial(M.Brushes.White, 70));
        group.Children.Add(new GeometryModel3D(Ball(.13), core));
        group.Freeze();
        return group;
    }

    internal static void Extrude(Model3DGroup group, Point3D[] face, double thickness, Material material, Material edge, Material? side = null)
    {
        Point3D[] rear = face.Select(p => new Point3D(p.X, p.Y, p.Z - thickness)).ToArray();
        Polygon(group, face, material); Polygon(group, rear.Reverse().ToArray(), material);
        for (int i = 0; i < face.Length; i++)
        {
            int next = (i + 1) % face.Length;
            Polygon(group, [face[i], rear[i], rear[next], face[next]], side ?? material);
            Tube(group, face[i], face[next], .006, edge);
            Tube(group, rear[i], face[i], .005, edge);
        }
    }
    internal static void Polygon(Model3DGroup group, Point3D[] points, Material material)
    {
        MeshGeometry3D mesh = new() { Positions = new(points) };
        Vector3D normal = Vector3D.CrossProduct(points[1] - points[0], points[2] - points[0]);
        normal.Normalize();
        double left = points.Min(point => point.X), width = Math.Max(.001, points.Max(point => point.X) - left);
        double bottom = points.Min(point => point.Y), height = Math.Max(.001, points.Max(point => point.Y) - bottom);
        foreach (Point3D point in points)
        {
            mesh.Normals.Add(normal);
            mesh.TextureCoordinates.Add(new((point.X - left) / width, 1 - (point.Y - bottom) / height));
        }
        for (int i = 1; i < points.Length - 1; i++)
        { mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 1); }
        mesh.Freeze();
        group.Children.Add(new GeometryModel3D(mesh, material) { BackMaterial = material });
    }
    internal static void Tube(Model3DGroup group, Point3D from, Point3D to, double radius, Material material)
    {
        MeshGeometry3D mesh = new();
        AppendTube(mesh, from, to, radius);
        mesh.Freeze();
        group.Children.Add(new GeometryModel3D(mesh, material) { BackMaterial = material });
    }

    private static void AppendTube(MeshGeometry3D mesh, Point3D from, Point3D to, double radius)
    {
        Vector3D direction = to - from;
        if (direction.Length < .000001) return;
        direction.Normalize();
        Vector3D u = Vector3D.CrossProduct(direction, Math.Abs(direction.Y) < .9 ? new(0, 1, 0) : new(1, 0, 0));
        u.Normalize();
        Vector3D v = Vector3D.CrossProduct(direction, u);
        int first = mesh.Positions.Count;
        const int segments = 10;
        for (int i = 0; i < segments; i++)
        {
            Vector3D radial = (u * Math.Cos(i * Math.Tau / segments) + v * Math.Sin(i * Math.Tau / segments)) * radius;
            mesh.Positions.Add(from + radial); mesh.Positions.Add(to + radial);
            mesh.TextureCoordinates.Add(new((from.X + .6) / 1.2, (.4 - from.Y) / .8));
            mesh.TextureCoordinates.Add(new((to.X + .6) / 1.2, (.4 - to.Y) / .8));
            Vector3D normal = radial; normal.Normalize();
            mesh.Normals.Add(normal); mesh.Normals.Add(normal);
        }
        for (int i = 0; i < segments; i++)
        {
            int a = first + i * 2, b = first + ((i + 1) % segments) * 2;
            foreach (int index in new[] { a, b, a + 1, b, b + 1, a + 1 }) mesh.TriangleIndices.Add(index);
        }
    }
    private static MeshGeometry3D Ball(double radius)
    {
        MeshGeometry3D mesh = new();
        const int lat = 32, lon = 48;
        for (int y = 0; y <= lat; y++)
        for (int x = 0; x <= lon; x++)
        {
            double phi = y * Math.PI / lat, theta = x * Math.Tau / lon;
            Vector3D normal = new(Math.Sin(phi) * Math.Cos(theta), Math.Cos(phi), Math.Sin(phi) * Math.Sin(theta));
            mesh.Positions.Add((Point3D)(normal * radius));
            mesh.Normals.Add(normal);
        }
        for (int y = 0; y < lat; y++)
        for (int x = 0; x < lon; x++)
        {
            int a = y * (lon + 1) + x, b = a + lon + 1;
            foreach (int index in new[] { a, a + 1, b, a + 1, b + 1, b }) mesh.TriangleIndices.Add(index);
        }
        mesh.Freeze(); return mesh;
    }
}
