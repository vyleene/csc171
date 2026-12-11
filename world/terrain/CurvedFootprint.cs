using System;
using Godot;

namespace Kinfield.Terrain;

// An oval whose centerline bends along its long axis and whose width can taper.
internal readonly struct CurvedFootprint(Transform2D ellipse, float bend = 0, float taper = 0)
{
    internal Vector2 Origin => ellipse.Origin;
    internal Transform2D Inverse { get; } = ellipse.AffineInverse();

    internal CurvedFootprint At(Vector2 origin) => new(new Transform2D(ellipse.X, ellipse.Y, origin), bend, taper);

    internal Vector2 PointAt(float angle, float contour)
    {
        var local = Vector2.FromAngle(angle) * contour;
        float along = Math.Clamp(local.X, -1f, 1f);
        local.Y = local.Y * (1 + taper * along) + bend * along * along;
        return ellipse * local;
    }

    internal float DistanceSquared(Vector2 point)
    {
        var local = Inverse * point;
        float along = Math.Clamp(local.X, -1f, 1f);
        float across = (local.Y - bend * along * along) / (1 + taper * along);
        return local.X * local.X + across * across;
    }

    internal float ExtentAlong(Vector2 axis, float contour = 1)
    {
        float across = axis.Dot(ellipse.Y);
        // Include the displaced centerline as well as the widest cross-section.
        return contour * new Vector2(axis.Dot(ellipse.X), across * (1 + Math.Abs(taper))).Length()
            + Math.Abs(across * bend);
    }
}
