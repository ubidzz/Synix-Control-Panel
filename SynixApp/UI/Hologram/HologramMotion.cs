// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Windows.Media.Media3D;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal sealed class FolderMotion
{
    internal required string Id { get; init; }
    internal Point3D Position;
    internal Point3D From;
    internal Point3D Target;
    internal double Elapsed;
    internal double Duration;
    internal double Facing;
    internal double FromFacing;
    internal Vector3D Velocity;
    internal double Pitch = 20, Roll, FloatTime, Phase, Speed, TargetFacing;
    internal bool Selected;
    internal bool Hovered;
}

internal sealed class HologramMotion(int seed)
{
    internal const double ShellRadius = 1.2;
    internal const double MaxCenterRadius = .94;
    internal const double CoreClearance = .38;
    internal static readonly Point3D SelectedPosition = new(0, .27, .86);
    private readonly Random _random = new(seed);
    private readonly Dictionary<string, FolderMotion> _folders = new(StringComparer.Ordinal);
    internal IReadOnlyCollection<FolderMotion> Folders => _folders.Values;

    internal void Synchronize(IEnumerable<string> ids)
    {
        HashSet<string> current = new(ids, StringComparer.Ordinal);
        foreach (string id in _folders.Keys.Except(current).ToArray()) _folders.Remove(id);
        foreach (string id in current)
        {
            if (_folders.ContainsKey(id)) continue;
            Point3D point = RandomPoint();
            // Spread small collections out immediately, including in the screen plane.
            for (int attempt = 0; attempt < 40 && _folders.Values.Any(other =>
                (other.Position - point).Length < .5 ||
                new Vector3D(other.Position.X - point.X, other.Position.Y - point.Y, 0).Length < .4); attempt++) point = RandomPoint();
            FolderMotion folder = new()
            {
                Id = id, Position = point, Facing = _random.NextDouble() * 70 - 35,
                Phase = _random.NextDouble() * Math.Tau, Speed = .23 + _random.NextDouble() * .09
            };
            Retarget(folder);
            _folders.Add(id, folder);
        }
    }

    internal void Select(string? id, bool reducedMotion)
    {
        foreach (FolderMotion folder in Folders)
        {
            bool selected = folder.Id == id;
            if (folder.Selected == selected)
            {
                if (selected && reducedMotion) { folder.Position = SelectedPosition; folder.Facing = 0; folder.Elapsed = folder.Duration; }
                continue;
            }
            folder.Selected = selected;
            folder.From = folder.Position;
            folder.FromFacing = folder.Facing;
            folder.Elapsed = 0;
            folder.Velocity = default;
            if (selected)
            {
                folder.Target = SelectedPosition;
                folder.Duration = .42;
                if (reducedMotion) { folder.Position = SelectedPosition; folder.Facing = 0; folder.Elapsed = .42; }
            }
            else Retarget(folder);
        }
    }

    internal void Hover(string? id)
    {
        foreach (FolderMotion folder in Folders)
        {
            if (folder.Hovered && folder.Id != id && !folder.Selected) Retarget(folder);
            folder.Hovered = folder.Id == id;
            if (folder.Hovered) folder.Velocity = default;
        }
    }

    internal void Step(double seconds, bool reducedMotion)
    {
        if (reducedMotion) return;
        seconds = Math.Clamp(seconds, 0, .05); // No catch-up teleport after sleep/lock.
        foreach (FolderMotion folder in Folders)
        {
            if (folder.Hovered && !folder.Selected) continue;
            folder.Elapsed += seconds;
            if (folder.Selected)
            {
                double t = Math.Clamp(folder.Elapsed / folder.Duration, 0, 1);
                double eased = t * t * (3 - 2 * t);
                folder.Position = Interpolate(folder.From, folder.Target, eased);
                folder.Facing = folder.FromFacing * (1 - eased);
                folder.Pitch += (20 - folder.Pitch) * Math.Min(1, seconds * 12);
                folder.Roll *= Math.Max(0, 1 - seconds * 12);
                continue;
            }
            if (folder.Elapsed >= folder.Duration || (folder.Target - folder.Position).Length < .22) Retarget(folder);
            // Steer with momentum rather than easing to a complete stop at every waypoint.
            // The look-ahead follows a curved path around the core.
            Vector3D direction = Interpolate(folder.Position, folder.Target, .12) - folder.Position;
            if (direction.Length > .000001) direction.Normalize();
            double blend = 1 - Math.Exp(-seconds * 2.4);
            folder.Velocity += (direction * folder.Speed - folder.Velocity) * blend;
            folder.Position = Constrain(folder.Position + folder.Velocity * seconds);
            folder.FloatTime += seconds;
            folder.Facing += (folder.TargetFacing - folder.Facing) * (1 - Math.Exp(-seconds * .8));
            folder.Pitch = 19 + 9 * Math.Sin(folder.FloatTime * .7 + folder.Phase);
            folder.Roll = 6 * Math.Sin(folder.FloatTime * .53 + folder.Phase * 1.7);
        }
        // A spatial grid keeps separation bounded even with many installed servers.
        Dictionary<(int, int, int), List<FolderMotion>> grid = new();
        const double distance = .32;
        foreach (FolderMotion folder in Folders)
        {
            var cell = Cell(folder.Position, distance);
            if (!grid.TryGetValue(cell, out var list)) grid[cell] = list = [];
            list.Add(folder);
        }
        foreach (FolderMotion folder in Folders)
        {
            if (folder.Selected || folder.Hovered) continue;
            var (x, y, z) = Cell(folder.Position, distance);
            Vector3D offset = new();
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
                if (grid.TryGetValue((x + dx, y + dy, z + dz), out var neighbors))
                    foreach (FolderMotion other in neighbors)
                    {
                        if (ReferenceEquals(folder, other)) continue;
                        Vector3D away = folder.Position - other.Position;
                        double length = away.Length;
                        if (length is > .001 and < distance) offset += away / length * ((distance - length) * seconds * 1.5);
                    }
            if (offset.Length > .015) { offset.Normalize(); offset *= .015; }
            folder.Position = Constrain(folder.Position + offset);
            folder.From = Constrain(folder.From + offset);
            folder.Target = Constrain(folder.Target + offset);
        }
    }

    private static (int, int, int) Cell(Point3D point, double size) =>
        ((int)Math.Floor(point.X / size), (int)Math.Floor(point.Y / size), (int)Math.Floor(point.Z / size));

    // Interpolate directions and radius separately so a path through the core
    // never flips to its opposite side when the linear midpoint reaches zero.
    internal static Point3D Interpolate(Point3D from, Point3D to, double t)
    {
        Vector3D a = (Vector3D)from, b = (Vector3D)to;
        double radiusA = a.Length, radiusB = b.Length;
        a.Normalize(); b.Normalize();
        double cosine = Math.Clamp(Vector3D.DotProduct(a, b), -1, 1);
        Vector3D direction;
        if (cosine > .9995) direction = a + (b - a) * t;
        else
        {
            Vector3D tangent = b - a * cosine;
            if (tangent.Length < .00001)
                tangent = Vector3D.CrossProduct(a, Math.Abs(a.Y) < .9 ? new(0, 1, 0) : new(1, 0, 0));
            tangent.Normalize();
            double angle = Math.Acos(cosine) * t;
            direction = a * Math.Cos(angle) + tangent * Math.Sin(angle);
        }
        direction.Normalize();
        return Constrain((Point3D)(direction * (radiusA + (radiusB - radiusA) * t)));
    }
    private void Retarget(FolderMotion folder)
    {
        folder.From = folder.Position;
        folder.Target = RandomPoint();
        for (int attempt = 0; attempt < 40 && (folder.Target - folder.Position).Length < .8; attempt++) folder.Target = RandomPoint();
        folder.Elapsed = 0;
        folder.Duration = 3.5 + _random.NextDouble() * 3;
        folder.TargetFacing = _random.NextDouble() * 100 - 50;
    }
    private Point3D RandomPoint()
    {
        Point3D point;
        do { point = new(_random.NextDouble() * 2 - 1, _random.NextDouble() * 2 - 1, _random.NextDouble() * 2 - 1); }
        while (((Vector3D)point).Length is < CoreClearance or > MaxCenterRadius);
        return point;
    }
    internal static Point3D Constrain(Point3D point)
    {
        Vector3D vector = (Vector3D)point;
        double length = vector.Length;
        if (length < .0001) return new(CoreClearance, 0, 0);
        return (Point3D)(vector * (Math.Clamp(length, CoreClearance, MaxCenterRadius) / length));
    }
}
