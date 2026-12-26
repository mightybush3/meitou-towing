using System.Globalization;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using MeitouTowing;
using VehicleFramework.Vehicles;

namespace TowingFixture;

/// <summary>
/// The test course, one step per tick on the serial inputs phase: a runabout and the trailer on the flattest ground near the
/// squad, hitched, driven through phases by direct control (a move order every tick). With MVT_CSV set, every tick's poses
/// are appended there. Also read: MVT_ENGINE (a runabout engine part), MVT_STIFFNESS and MVT_DAMPING (the drawbar's), and
/// MVT_NO_HITCH=1 (the control run).
/// </summary>
internal sealed class Course(Action<string> info, Action<string> error) : ITickSystem, Meitou.Modding.IModSaveData
{
    private enum Aim { None, Ahead, Left, Slalom, Back }

    /// <param name="Reset">Put the pair back at the start, straight, before the phase.</param>
    /// <param name="Ticks">How long it lasts once settled.</param>
    private sealed record Phase(string Name, int Ticks, Aim Aim, bool Reset);

    private static readonly Phase[] Phases =
    [
        new("straight", 300, Aim.Ahead, true),
        new("circle", 600, Aim.Left, true),
        new("slalom", 600, Aim.Slalom, true),
        new("stop", 180, Aim.None, false),
        new("restart", 240, Aim.Ahead, false),
        new("reverse", 240, Aim.Back, true),
        new("coast", 180, Aim.None, true),
        new("park", 240, Aim.None, false),
        new("pullaway", 150, Aim.Ahead, false),
    ];

    private const int Start = 120, Settle = 45;
    private const float CoastSpeed = 240, SeedAngle = 2 * MathF.PI / 180;

    private readonly string? _csv = Environment.GetEnvironmentVariable("MVT_CSV");
    // The control run: the same course with the trailer left behind.
    private readonly bool _hitched = Environment.GetEnvironmentVariable("MVT_NO_HITCH") is not "1";
    private VehicleId _tower, _trailer;
    private CharacterId _driver;
    private Vector3 _spot;
    private float _rest;
    private int _step;
    private bool _failed, _resumed;

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        if (_failed) return;
        try
        {
            if (_resumed)
            {
                // A loaded world looks at the squad: the course's ground must be awake again.
                _resumed = false;
                world.Commands.Enqueue(new FocusCommand(_spot) { Tick = world.Tick });
            }

            Run(world, world.SystemOf<VehicleSystem>() ?? throw new InvalidOperationException("no VehicleSystem"), ++_step);
        }
        catch (Exception e)
        {
            _failed = true;
            error($"FAIL course stopped at step {_step}: {e}");
        }
    }

    private void Run(World world, VehicleSystem vehicles, int step)
    {
        TowingSystem towing = world.SystemOf<TowingSystem>() ?? throw new InvalidOperationException("no TowingSystem");
        if (step == 1) towing.Tuning = Tuning();
        else if (step == 3) FindSpot(world);
        else if (step == 5) Spawn(world, vehicles);
        else if (step == 60) PlacePair(world, vehicles, Vector3.Zero);
        else if (step == 90 && _hitched) Check("hitched", towing.Hitch(world, _tower, _trailer));
        if (step < Start) return;

        int at = step - Start;
        foreach (Phase phase in Phases)
        {
            int length = phase.Ticks + (phase.Reset ? Settle : 0);
            if (at >= length)
            {
                at -= length;
                continue;
            }

            Step(world, vehicles, towing, phase, phase.Reset ? at - Settle : at, phase.Reset && at == 0);
            return;
        }

        if (at == 0) info("mvt-fixture done");
    }

    private void Step(World world, VehicleSystem vehicles, TowingSystem towing, Phase phase, int tick, bool reset)
    {
        CharacterId driver = View(world, vehicles, _tower).Riders[0];
        if (reset)
        {
            // Stopping the old move first: a kept one drove on after the teleport.
            world.Commands.Enqueue(new StopVehicle(_tower) { Tick = world.Tick });
            // Unhitched over the teleport: the shove queued last tick would land at its old point, a hundred units off.
            towing.Unhitch(_trailer);
            PlacePair(world, vehicles, Vector3.Zero);
            return;
        }

        if (tick == 5 - Settle && phase.Reset && _hitched) Check("hitched again", towing.Hitch(world, _tower, _trailer));

        if (tick < 0) return;
        if (tick == 0 && phase.Name == "reverse") PlacePair(world, vehicles, Vector3.Zero, SeedAngle);
        if (tick == 0 && phase.Name == "coast")
        {
            _driver = driver;
            if (!driver.IsNone) vehicles.Unseat(world, driver);
            PlacePair(world, vehicles, new Vector3(0, 0, CoastSpeed));
        }

        if (tick == 0 && phase.Name == "pullaway") Check("the driver gets back in", vehicles.Seat(world, _tower, _driver, 0));

        VehicleSnapshot tower = View(world, vehicles, _tower), trailer = View(world, vehicles, _trailer);
        if (phase.Aim != Aim.None && !tower.Riders[0].IsNone)
        {
            Vector3 forward = Vector3.Transform(Vector3.UnitZ, tower.Rotation) with { Y = 0 };
            forward = Vector3.Normalize(forward);
            var left = new Vector3(forward.Z, 0, -forward.X);
            float along = tower.Position.Z - _spot.Z + 100;
            Vector3 goal = phase.Aim switch
            {
                Aim.Ahead => tower.Position + forward * 1000,
                // 70 degrees off the nose: full lock, and not so far round that it backs.
                Aim.Left => tower.Position + forward * 27 + left * 75,
                Aim.Slalom => new Vector3(_spot.X + 50 * MathF.Sin(MathF.Tau * along / 400), 0, _spot.Z + along),
                _ => tower.Position - forward * 80,
            };
            goal.Y = world.Walkability.TerrainHeight(goal.X, goal.Z);
            world.Commands.Enqueue(new MoveOrder([tower.Riders[0]], goal) { Tick = world.Tick });
        }

        Log(phase.Name, tick, tower, trailer, towing.Count);
    }

    private static DrawbarTuning Tuning()
    {
        float Read(string name, float fallback) =>
            float.TryParse(Environment.GetEnvironmentVariable(name), CultureInfo.InvariantCulture, out float value) ? value : fallback;
        return new DrawbarTuning(Read("MVT_STIFFNESS", DrawbarTuning.Default.Stiffness), Read("MVT_DAMPING", DrawbarTuning.Default.Damping));
    }

    /// <summary>The corridor with the least rise and fall, 400 wide and 2000 long towards +Z.</summary>
    private void FindSpot(World world)
    {
        CharacterTable table = world.Characters;
        var squad = world.Squads.Find(world.Player.Squad) ?? throw new InvalidOperationException("no player squad");
        table.TryResolveNext(squad.Leader, out int leader);
        Vector3 home = table.Next[leader].Position;
        float best = float.MaxValue;
        for (int i = -40; i <= 40; i++)
        for (int k = -40; k <= 40; k++)
        {
            float x = home.X + i * 250, z = home.Z + k * 250, low = float.MaxValue, high = float.MinValue;
            for (int dx = -200; dx <= 200; dx += 100)
            for (int dz = -200; dz <= 1800 && high - low < best; dz += 100)
            {
                float h = world.Walkability.TerrainHeight(x + dx, z + dz);
                (low, high) = (MathF.Min(low, h), MathF.Max(high, h));
            }

            if (low > WorldWater.Height + 20 && high - low < best) (best, _spot) = (high - low, new Vector3(x, 0, z));
        }

        _spot.Y = world.Walkability.TerrainHeight(_spot.X, _spot.Z);
        info($"mvt course at {_spot}, {best:F1} units of rise over it, {Vector3.Distance(home, _spot):F0} from the squad");
        world.Commands.Enqueue(new FocusCommand(_spot) { Tick = world.Tick });
    }

    private void Spawn(World world, VehicleSystem vehicles)
    {
        // Every slot that a runabout needs to drive: a dictionary of parts replaces the stock ones altogether.
        var parts = new Dictionary<string, string>
        {
            ["mv-engine"] = Environment.GetEnvironmentVariable("MVT_ENGINE") is { Length: > 0 } engine ? engine : "mv-engine-scrap",
            ["mv-tyres"] = "mv-tyres-road",
            ["mv-bay"] = "mv-bay-bench",
        };
        _tower = vehicles.Spawn(world, "mv-runabout", _spot, 0, parts);
        _trailer = vehicles.Spawn(world, Trailer.Id, _spot - new Vector3(0, 0, 35), 0);
        Check("spawned the runabout and the trailer", !_tower.IsNone && !_trailer.IsNone);
    }

    /// <summary>
    /// Puts both at the start, the trailer's hitch on the tower's, turned <paramref name="angle"/> about it, and seats a driver
    /// when the seat is empty.
    /// </summary>
    private void PlacePair(World world, VehicleSystem vehicles, Vector3 velocity, float angle = 0)
    {
        VehicleSnapshot tower = View(world, vehicles, _tower);
        if (_rest == 0)
        {
            _rest = tower.Position.Y - world.Walkability.TerrainHeight(tower.Position.X, tower.Position.Z);
            CharacterTable table = world.Characters;
            var squad = world.Squads.Find(world.Player.Squad) ?? throw new InvalidOperationException("no player squad");
            CharacterId driver = squad.Members.OrderBy(m => m.Slot).FirstOrDefault(m =>
                table.TryResolveNext(m, out int s) && table.Next[s].Alive
                && table.Cold(s) is { Animal: null, IsPlayer: true, ModHold: null, Medical: not { Incapacitated: true } }, CharacterId.None);
            Check("the driver takes the seat", vehicles.Seat(world, _tower, driver, 0));
        }

        HitchPoints.TryTow(tower.Definition.Id, out Vector3 tow);
        HitchPoints.TryEye(Trailer.Id, out Vector3 eye);
        Vector3 front = _spot with { Y = _spot.Y + _rest };
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
        Vector3 back = front + tow - Vector3.Transform(eye, turn);
        back.Y = world.Walkability.TerrainHeight(back.X, back.Z) + _rest;
        world.Commands.Enqueue(new PlaceVehicle(_tower, front, Quaternion.Identity) { Velocity = velocity, Tick = world.Tick });
        world.Commands.Enqueue(new PlaceVehicle(_trailer, back, turn) { Velocity = velocity, Tick = world.Tick });
    }

    private void Log(string phase, int tick, VehicleSnapshot tower, VehicleSnapshot trailer, int links)
    {
        if (_csv is null) return;
        static Vector3 At(VehicleSnapshot v, Vector3 local) => v.Position + Vector3.Transform(local, v.Rotation);
        static string Row(VehicleSnapshot v, Vector3 axle)
        {
            Vector3 f = Vector3.Transform(Vector3.UnitZ, v.Rotation), up = Vector3.Transform(Vector3.UnitY, v.Rotation), a = At(v, axle);
            return string.Create(CultureInfo.InvariantCulture,
                $"{v.Position.X:F3},{v.Position.Z:F3},{MathF.Atan2(f.X, f.Z):F5},{v.Speed:F2},{(v.Held ? 1 : 0)},{up.Y:F3},{a.X:F3},{a.Z:F3}");
        }

        HitchPoints.TryTow(tower.Definition.Id, out Vector3 tow);
        HitchPoints.TryEye(trailer.Definition.Id, out Vector3 eye);
        Vector3 gap = At(trailer, eye) - At(tower, tow);
        File.AppendAllText(_csv, string.Create(CultureInfo.InvariantCulture,
            $"{phase},{tick},{Row(tower, new Vector3(0, 0, -11))},{Row(trailer, new Vector3(0, 0, Trailer.AxleZ))},{gap.X:F4},{gap.Y:F4},{gap.Z:F4},{links}\n"));
    }

    private void Check(string what, bool ok) => info($"{(ok ? "PASS" : "FAIL")} {what}");

    private static VehicleSnapshot View(World world, VehicleSystem vehicles, VehicleId id) =>
        vehicles.View(world, id) ?? throw new InvalidOperationException("the vehicle is gone");

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(_step);
        w.Write(_tower.Value);
        w.Write(_trailer.Value);
        w.Write(_spot.X);
        w.Write(_spot.Y);
        w.Write(_spot.Z);
        w.Write(_rest);
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        _step = r.ReadInt32();
        _tower = new VehicleId(r.ReadInt32());
        _trailer = new VehicleId(r.ReadInt32());
        _spot = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        _rest = r.ReadSingle();
        _resumed = true;
    }
}
