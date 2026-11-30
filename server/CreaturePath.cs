// SPDX-License-Identifier: AGPL-3.0-only
namespace MODAC2.Server;

/// <summary>
/// One step of a creature's walk (a chase, the walk home, a raid): towards its target over the ground. Outdoors the step does
/// not pass through a wall, building, rock or tree (the landscape models' collision polygons, at eye height as
/// <see cref="SurfacePlacement.OutdoorSight"/> judges them); a creature that meets one goes round it, trying steps turned
/// further and further from the straight line (35, 70 and 105 degrees to either side) and keeping to the side it turned to
/// while it is still blocked, so it follows the obstacle instead of swinging back and forth (0.4.51, the 1.0.00 list's
/// "pathing around obstacles"; before, creatures walked straight through models). With no way round (a creature placed inside
/// a rock or a tree, or cornered) it takes the straight step over the ground as before, so nothing that moved before is held.
/// Indoors, where the server knows rooms but not walls, the step stays straight.
/// </summary>
internal static class CreaturePath
{
    /// <summary>The 2002 heading byte (0-255, a turn) of a direction over the ground.</summary>
    public static byte HeadingOf(float dx, float dy)
    {
        var value = (int)MathF.Round(MathF.Atan2(dx, dy) * 255 / (2 * MathF.PI));
        return (byte)((value % 256 + 256) % 256);
    }

    /// <param name="detourSide">The side the walker last turned to (1 left, -1 right, 0 none); updated.</param>
    /// <returns>Where the step ends, standing on a surface, and the heading it faces; null when there is no step at all.</returns>
    public static (Placement At, byte Heading)? Step(SurfacePlacement surfaces, Placement start, Placement target, float maximumStep, ref int detourSide)
    {
        if (OutdoorGrid.Step(start.Cell, start.X, start.Y, start.Z, target.Cell, target.X, target.Y, target.Z, maximumStep) is not { } next)
            return null;
        var outdoors = OutdoorGrid.IsOutdoor(start.Cell) && OutdoorGrid.IsOutdoor(next.Cell);
        Placement? Open(uint cell, float x, float y, float z, byte facing)
        {
            if (surfaces.Ground(start with { Cell = cell, X = x, Y = y, Z = z, Heading = facing }) is not { } standing) return null;
            return outdoors && OutdoorGrid.IsOutdoor(standing.Cell) && !surfaces.OutdoorSight(start, standing) ? null : standing;
        }
        var heading = HeadingOf(next.DX, next.DY);
        if (Open(next.Cell, next.X, next.Y, next.Z, heading) is { } straight) { detourSide = 0; return (straight, heading); }
        if (!outdoors) return null;
        var length = MathF.Sqrt(next.DX * next.DX + next.DY * next.DY);
        if (length <= 0.05f) return null;
        var stride = Math.Min(maximumStep, length);
        float ux = next.DX / length, uy = next.DY / length;
        // Not yet going round: the smallest turn to either side. Already going round: every turn to that side first.
        var keep = (float)detourSide;
        var turns = keep == 0 ? new[] { 35f, -35f, 70f, -70f, 105f, -105f }
            : new[] { 35f * keep, 70f * keep, 105f * keep, -35f * keep, -70f * keep, -105f * keep };
        foreach (var degrees in turns)
        {
            var turn = degrees * MathF.PI / 180;
            float rx = ux * MathF.Cos(turn) - uy * MathF.Sin(turn), ry = ux * MathF.Sin(turn) + uy * MathF.Cos(turn);
            var (cell, x, y) = OutdoorGrid.Offset(start.Cell, start.X, start.Y, rx * stride, ry * stride);
            var facing = HeadingOf(rx, ry);
            if (Open(cell, x, y, start.Z, facing) is not { } around) continue;
            detourSide = degrees > 0 ? 1 : -1;
            return (around, facing);
        }
        return surfaces.Ground(start with { Cell = next.Cell, X = next.X, Y = next.Y, Z = next.Z, Heading = heading }) is { } anyway
            ? (anyway, heading) : null;
    }
}
