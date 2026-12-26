using Meitou.Modding;
using Meitou.Simulation;
using VehicleFramework;

namespace MeitouTowing;

/// <summary>Entry point: registers the test trailer and the towing system.</summary>
public sealed class TowingMod : IMod
{
    public void Initialize(ModContext context)
    {
        var framework = context.Dependency<VehicleFrameworkMod>(VehicleFrameworkMod.Id)
            ?? throw new InvalidOperationException("Vehicle Framework is not loaded");
        framework.AddVehicle(Trailer.Definition() with { Translate = context.Tr });
        // At the end, so its SlowWorld reads the vehicles after the framework has stepped them.
        context.AddSystem("towing", _ => new TowingSystem(context.Log, context.LogError), SystemAnchor.End);
    }
}
