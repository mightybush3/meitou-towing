using Meitou.Modding;
using Meitou.Simulation;
using VehicleFramework;
using VehicleFramework.Vehicles;

namespace TowingFixture;

public sealed class FixtureMod : IMod
{
    public void Initialize(ModContext context)
    {
        context.Dependency<VehicleFrameworkMod>(VehicleFrameworkMod.Id)!.AddListener(new Damage(context.Log));
        // mod-check builds several worlds: each gets a script of its own.
        context.AddSystem("mvt-fixture", _ => new Course(context.Log, context.LogError), SystemAnchor.End);
    }

    private sealed class Damage(Action<string> info) : IVehicleListener
    {
        public void Damaged(World world, VehicleSystem vehicles, VehicleId vehicle, float damage) =>
            info($"DAMAGE vehicle {vehicle.Value} {damage:F1} at tick {world.Tick}");
    }
}
