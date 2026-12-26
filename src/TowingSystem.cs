using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using VehicleFramework.Vehicles;

namespace MeitouTowing;

/// <summary>
/// The hitch table and its drawbar. After the framework's step each tick it reads both vehicles' poses and queues a
/// <see cref="ShoveVehicle"/> at each hitch point, which the framework applies before its next step. Public API only: one
/// impulse a tick, level with the ground. The shove lands a tick later at the world point it was aimed at: a teleport queued
/// ahead of it (a mod's PlaceVehicle earlier in the same tick) makes that one shove spin the vehicle. Unhitch first.
/// </summary>
public sealed class TowingSystem(Action<string> info, Action<string> error) : ITickSystem, IStateHashed, IModSaveData
{
    /// <summary>
    /// With both vehicles this slow, a hitch within this gap is left alone, so they can park (a shove wakes them and restarts
    /// the framework's two-second count). The trailer cannot brake, so on a slope it creeps out to this gap and is pulled back:
    /// at 0.25 that came round within the two seconds and neither vehicle ever parked.
    /// </summary>
    private const float RestGap = 1.5f, RestSpeed = 1;

    /// <summary>A hitch further apart than this has come off.</summary>
    private const float BreakGap = 20;

    /// <summary>A hitch point that moved further than this in a tick was put there, not driven.</summary>
    private const float Jump = 30;

    /// <summary>The most one tick changes the trailer's speed (units per second).</summary>
    private const float MostChange = 40;

    /// <summary>The furthest two points may be apart to be coupled.</summary>
    public const float CoupleReach = 3;

    private sealed class Link
    {
        public VehicleId Tower, Trailer;
        public Vector2 LastTower, LastTrailer;
        public bool HasLast;
    }

    private readonly List<Link> _links = [];
    private List<SavedHitch>? _loaded;
    private World? _world;
    private bool _failed;

    /// <summary>For tuning runs; not saved.</summary>
    public DrawbarTuning Tuning { get; set; } = DrawbarTuning.Default;

    public int Count => _links.Count;

    /// <summary>Couples <paramref name="trailer"/> behind <paramref name="tower"/> if their hitch points are close (serial phases).</summary>
    public bool Hitch(World world, VehicleId tower, VehicleId trailer)
    {
        VehicleSystem? vehicles = world.SystemOf<VehicleSystem>();
        if (vehicles?.View(world, tower) is not { } front || vehicles.View(world, trailer) is not { } back || tower == trailer
            || _links.Any(l => l.Trailer == trailer || l.Tower == tower)
            || !HitchPoints.TryTow(front.Definition.Id, out Vector3 tow) || !HitchPoints.TryEye(back.Definition.Id, out Vector3 eye)
            || Vector2.Distance(Flat(At(front, tow)), Flat(At(back, eye))) > CoupleReach)
            return false;

        _links.Add(new Link { Tower = tower, Trailer = trailer });
        _links.Sort((a, b) => a.Trailer.Value.CompareTo(b.Trailer.Value));
        return true;
    }

    public void Unhitch(VehicleId trailer) => _links.RemoveAll(l => l.Trailer == trailer);

    public void SlowWorld(World world)
    {
        _world = world;
        if (_failed) return;
        try
        {
            VehicleSystem? vehicles = world.SystemOf<VehicleSystem>();
            if (vehicles is null) return;
            Restore(world, vehicles);
            for (int i = 0; i < _links.Count; i++)
                if (!Pull(world, vehicles, _links[i])) _links.RemoveAt(i--);
        }
        catch (Exception e)
        {
            // Never take the game down: towing stops, once, with the reason.
            _failed = true;
            _links.Clear();
            error($"towing off: {e}");
        }
    }

    /// <summary>One tick of one drawbar; false when the link is over.</summary>
    private bool Pull(World world, VehicleSystem vehicles, Link link)
    {
        if (vehicles.View(world, link.Tower) is not { } tower || vehicles.View(world, link.Trailer) is not { } trailer
            || !HitchPoints.TryTow(tower.Definition.Id, out Vector3 tow) || !HitchPoints.TryEye(trailer.Definition.Id, out Vector3 eye))
            return false;

        Vector3 front = At(tower, tow), back = At(trailer, eye);
        Vector2 at = Flat(front), eyeAt = Flat(back), gap = eyeAt - at;
        if (gap.Length() > BreakGap)
        {
            info($"towing: vehicle {link.Trailer.Value} came off vehicle {link.Tower.Value} ({gap.Length():F1} apart)");
            return false;
        }

        float dt = world.TickSeconds;
        bool moved = link.HasLast && Vector2.Distance(at, link.LastTower) < Jump && Vector2.Distance(eyeAt, link.LastTrailer) < Jump;
        Vector2 velocity = moved ? ((eyeAt - link.LastTrailer) - (at - link.LastTower)) / dt : Vector2.Zero;
        (link.LastTower, link.LastTrailer, link.HasLast) = (at, eyeAt, true);
        if (gap.Length() < RestGap && velocity.Length() < RestSpeed && MathF.Abs(tower.Speed) < RestSpeed
            && MathF.Abs(trailer.Speed) < RestSpeed)
            return true;

        HitchBody pulling = Body(tower, front), pulled = Body(trailer, back);
        Vector2 impulse = Drawbar.Impulse(pulling, pulled, gap, velocity, Tuning, dt);
        float most = MostChange * pulled.Mass;
        if (impulse.Length() > most) impulse *= most / impulse.Length();

        // The framework multiplies by the vehicle's loaded mass, which it does not publish: the definition's stands in.
        var push = new Vector3(impulse.X, 0, impulse.Y);
        world.Commands.Enqueue(new ShoveVehicle(link.Trailer, push / pulled.Mass) { At = back, Tick = world.Tick });
        world.Commands.Enqueue(new ShoveVehicle(link.Tower, -push / pulling.Mass) { At = front, Tick = world.Tick });
        return true;
    }

    private static HitchBody Body(VehicleSnapshot v, Vector3 hitch)
    {
        VehicleDefinition d = v.Definition;
        return new HitchBody(d.Mass, HitchBody.BoxYawInertia(d.Mass, d.MassSize ?? d.Size), Flat(hitch - At(v, d.CentreOfMass)));
    }

    private static Vector3 At(VehicleSnapshot v, Vector3 local) => v.Position + Vector3.Transform(local, v.Rotation);

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_links.Count);
        foreach (Link link in _links)
        {
            hasher.Add(link.Tower.Value);
            hasher.Add(link.Trailer.Value);
            hasher.Add(link.LastTower.X);
            hasher.Add(link.LastTower.Y);
            hasher.Add(link.LastTrailer.X);
            hasher.Add(link.LastTrailer.Y);
            hasher.Add(link.HasLast ? 1 : 0);
        }
    }

    public void Write(Stream stream)
    {
        if (_loaded is { } pending)
        {
            HitchSave.Write(stream, pending);
            return;
        }

        VehicleSystem? vehicles = _world?.SystemOf<VehicleSystem>();
        List<SavedHitch> rows = vehicles is null ? [] :
            [.. _links.Select(l => new SavedHitch(Rank(_world!, vehicles, l.Tower), Rank(_world!, vehicles, l.Trailer),
                l.LastTower, l.LastTrailer, l.HasLast))];
        HitchSave.Write(stream, rows);
    }

    // The vehicles may not be back yet when this is read: the rows wait for the first tick.
    public void Read(Stream stream) => _loaded = HitchSave.Read(stream);

    private void Restore(World world, VehicleSystem vehicles)
    {
        if (_loaded is not { } rows) return;
        _loaded = null;
        foreach (SavedHitch row in rows)
        {
            VehicleId tower = AtRank(world, vehicles, row.Tower), trailer = AtRank(world, vehicles, row.Trailer);
            if (tower.IsNone || trailer.IsNone) continue;
            _links.Add(new Link
            {
                Tower = tower, Trailer = trailer, LastTower = row.LastTower, LastTrailer = row.LastTrailer, HasLast = row.HasLast,
            });
        }
    }

    /// <summary>How many living vehicles have a lower number: the framework has no public list of them, so the ids are probed.</summary>
    private static int Rank(World world, VehicleSystem vehicles, VehicleId id)
    {
        int rank = 0;
        for (int i = 1; i < id.Value; i++)
            if (vehicles.View(world, new VehicleId(i)) is not null) rank++;
        return rank;
    }

    private static VehicleId AtRank(World world, VehicleSystem vehicles, int rank)
    {
        // Right after a load the numbers have no gaps.
        var id = new VehicleId(rank + 1);
        return vehicles.View(world, id) is null ? VehicleId.None : id;
    }
}
