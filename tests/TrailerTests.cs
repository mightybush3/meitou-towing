using VehicleFramework.Vehicles;
using Xunit;

namespace MeitouTowing.Tests;

public class TrailerTests
{
    private static readonly VehicleDefinition Definition = Trailer.Definition();

    [Fact]
    public void TheFrameworkAcceptsTheDefinition() => Assert.Null(Definition.Problem());

    [Fact]
    public void ItRollsFree()
    {
        Assert.Equal(0, Definition.Braking);
        Assert.DoesNotContain(Definition.Wheels, w => w.Steers);
    }

    [Fact]
    public void TheJockeyWheelStandsLevelWithTheAxleAndHoldsNothingSideways()
    {
        Assert.Single(Definition.Wheels.Select(w => MathF.Round(w.Mount.Y - w.Radius, 3)).Distinct());
        Assert.Equal(0, Definition.Wheels.Single(w => w.Mount.X == 0).Grip);
    }

    [Fact]
    public void TheDrawbarIsSeventeenAndAHalfLong()
    {
        Assert.True(HitchPoints.TryEye(Trailer.Id, out var eye));
        Assert.Equal(17.5f, eye.Z - Trailer.AxleZ);
    }
}
