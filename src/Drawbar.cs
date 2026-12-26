using System.Numerics;

namespace MeitouTowing;

/// <summary>One end of the drawbar as the solve sees it: a body's mass, its turning inertia about the vertical, and the hitch
/// point from its centre of mass (world X and Z).</summary>
public readonly record struct HitchBody(float Mass, float YawInertia, Vector2 Arm)
{
    /// <summary>The yaw inertia of the box a vehicle's mass is spread over.</summary>
    public static float BoxYawInertia(float mass, Vector3 size) => mass * (size.X * size.X + size.Z * size.Z) / 12;
}

/// <summary>How hard the drawbar pulls: the shares of the gap and of the closing speed it takes out each tick.</summary>
public readonly record struct DrawbarTuning(float Stiffness, float Damping)
{
    public static DrawbarTuning Default => new(0.5f, 0.8f);
}

/// <summary>
/// A spring and damper between two hitch points, level with the ground. Written as shares per tick and solved with each
/// body's effective mass at its hitch: a hitch far from the centre of mass turns a body more easily than it moves it (a
/// trailer's eye pushed sideways weighs about a tenth of the trailer), so one fixed spring rate would be unstable there.
/// </summary>
public static class Drawbar
{
    /// <summary>
    /// The impulse on the trailer (world X and Z; the tower takes its opposite). <paramref name="gap"/> is from the tower's
    /// hitch to the trailer's, <paramref name="velocity"/> the trailer's hitch point's less the tower's.
    /// </summary>
    public static Vector2 Impulse(in HitchBody tower, in HitchBody trailer, Vector2 gap, Vector2 velocity, DrawbarTuning tuning, float dt)
    {
        // K: how far the two points' relative velocity changes per unit of impulse.
        float xx = 0, xz = 0, zz = 0;
        Add(tower, ref xx, ref xz, ref zz);
        Add(trailer, ref xx, ref xz, ref zz);
        float det = xx * zz - xz * xz;
        if (!(det > 0)) return Vector2.Zero;

        Vector2 change = -(gap * (tuning.Stiffness / dt) + velocity * tuning.Damping);
        return new Vector2(zz * change.X - xz * change.Y, xx * change.Y - xz * change.X) / det;
    }

    private static void Add(in HitchBody body, ref float xx, ref float xz, ref float zz)
    {
        float move = 1 / body.Mass, turn = 1 / body.YawInertia;
        (float x, float z) = (body.Arm.X, body.Arm.Y);
        xx += move + turn * z * z;
        xz -= turn * x * z;
        zz += move + turn * x * x;
    }
}
