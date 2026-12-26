using System.Numerics;
using Xunit;

namespace MeitouTowing.Tests;

public class DrawbarTests
{
    private static readonly HitchBody Tower = new(450, HitchBody.BoxYawInertia(450, new(16, 6, 36)), new(0, -19));
    private static readonly HitchBody Pulled = new(150, HitchBody.BoxYawInertia(150, new(14, 4, 14)), new(3, 16));

    /// <summary>A point's change of velocity from an impulse on its own body.</summary>
    private static Vector2 Change(in HitchBody body, Vector2 impulse)
    {
        float spin = (body.Arm.Y * impulse.X - body.Arm.X * impulse.Y) / body.YawInertia;
        return impulse / body.Mass + new Vector2(body.Arm.Y, -body.Arm.X) * spin;
    }

    [Theory]
    [InlineData(1, 0, 0, 0)]
    [InlineData(0, 1, 0, 0)]
    [InlineData(0.3f, -0.2f, 5, 8)]
    public void TheImpulsesTakeOutTheAskedShares(float gapX, float gapZ, float vx, float vz)
    {
        const float dt = 1f / 30;
        var tuning = new DrawbarTuning(0.25f, 0.8f);
        Vector2 gap = new(gapX, gapZ), velocity = new(vx, vz);

        Vector2 impulse = Drawbar.Impulse(Tower, Pulled, gap, velocity, tuning, dt);

        Vector2 changed = Change(Pulled, impulse) - Change(Tower, -impulse);
        Vector2 expected = -(gap * (tuning.Stiffness / dt) + velocity * tuning.Damping);
        Assert.Equal(expected.X, changed.X, 3);
        Assert.Equal(expected.Y, changed.Y, 3);
    }

    [Fact]
    public void AHitchAtRestAndTogetherGetsNothing() =>
        Assert.Equal(Vector2.Zero, Drawbar.Impulse(Tower, Pulled, Vector2.Zero, Vector2.Zero, DrawbarTuning.Default, 1f / 30));

    [Fact]
    public void ASidewaysPullWeighsFarLessThanTheTrailer()
    {
        // Why the solve uses the effective mass: pushed sideways at its eye the trailer mostly turns.
        float along = Drawbar.Impulse(Tower, Pulled with { Arm = new(0, 16) }, new(0, 1), Vector2.Zero, DrawbarTuning.Default, 1f / 30).Length();
        float across = Drawbar.Impulse(Tower, Pulled with { Arm = new(0, 16) }, new(1, 0), Vector2.Zero, DrawbarTuning.Default, 1f / 30).Length();
        Assert.True(across < along / 3, $"across {across}, along {along}");
    }
}
