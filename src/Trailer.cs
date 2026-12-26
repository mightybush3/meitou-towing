using System.Numerics;
using VehicleFramework.Vehicles;

namespace MeitouTowing;

/// <summary>
/// The M0 test trailer: a box on a free-rolling two-wheel axle, with a small gripless jockey wheel under its tongue.
/// The framework takes no ground vehicle with under three wheels or with none driven, hence the jockey and the driven axle
/// (nobody ever drives it, so it never gets throttle). Braking = 0: the framework brakes an unmanned vehicle fully.
/// The meshes are placeholders borrowed from the runabout.
/// </summary>
public static class Trailer
{
    public const string Id = "mvt-trailer";

    private const float HubY = -3.2f, Radius = 3.4f, Width = 2, Track = 8, JockeyRadius = 1.5f;

    /// <summary>A hub at rest hangs (1 - Rest) * Travel = 1.8 under its mount.</summary>
    private const float Hang = 1.8f;

    public const float AxleZ = -1.5f;

    public static VehicleDefinition Definition() => new(Id)
    {
        Name = "Test trailer",
        Size = new Vector3(14, 4, 14),
        Mass = 150,
        DesignLoad = 100,
        Health = 200,
        // Ahead of the axle, so it leans on its tongue.
        CentreOfMass = new Vector3(0, -1, 0),
        Power = VehiclePower.Engine(1),
        Resistance = 0.001f,
        Braking = 0,
        Impacts = new CharacterImpacts(),
        Parts = [new VehiclePart("mv_runabout_module_cargo.mesh")],
        Wheels =
        [
            Axle(Track),
            Axle(-Track),
            // Level with the axle's wheels at the ground: the same underside, a smaller wheel.
            new WheelDefinition(new Vector3(0, HubY - Radius + JockeyRadius + Hang, 12), JockeyRadius) { Grip = 0, Share = 0.25f },
        ],
        Seats = [new SeatDefinition(new Vector3(0, -2, 0)) { Name = "Driver", Driver = true, Secured = false }],
    };

    private static WheelDefinition Axle(float x) => new(new Vector3(x, HubY + Hang, AxleZ), Radius)
    {
        Driven = true,
        Width = Width,
        Mesh = "mv_runabout_wheel.mesh",
        MeshSize = new Vector2(Radius, Width),
        Mirrored = x < 0,
    };
}
