using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;

// TowingRunner check <save> <ticks> <mod folder>...            mod-check's comparison (1 thread twice, then 4)
// TowingRunner run <save> <ticks> <mod folder>...              one world, ticked
// TowingRunner reload <save> <ticks> <at> <out> <mod folder>... ticked to <at>, saved to <out>, loaded from there, ticked to <ticks>
//
// Each with the data phase run between preparing and starting the mods, as the game does. Reads the game folders only; the save
// given should be a copy.
internal static class Program
{
    private static readonly string GameDir = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .First(a => a.Key == "MeitouGameDir").Value!;

    private static int Main(string[] args)
    {
        if (args.Length < 4 || args[0] is not ("check" or "run" or "reload") || !int.TryParse(args[2], out int ticks))
        {
            Console.Error.WriteLine("usage: TowingRunner check|run <save> <ticks> <mod folder>... | reload <save> <ticks> <at> <out> <mod folder>...");
            return 2;
        }

        AssemblyLoadContext.Default.Resolving += (context, name) =>
            Path.Combine(GameDir, name.Name + ".dll") is var path && File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        int code = Run(args, ticks);
        // A thread of the game's or a mod's can outlive the run: nothing of it is wanted now.
        Environment.Exit(code);
        return code;
    }

    // Apart from Main, so the game's types are bound only once the resolver is in place.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string[] args, int ticks)
    {
        string save = Path.GetFullPath(args[1]);
        int firstMod = args[0] == "reload" ? 5 : 3;
        List<string> folders = [.. args[firstMod..].Select(Path.GetFullPath)];

        Type check = Assembly.LoadFrom(Path.Combine(GameDir, "meitou-tools.dll")).GetTypes().Single(t => t.Name == "ModCheck");
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
        object Call(string name, params object[] parameters) => check.GetMethod(name, Hidden)!.Invoke(null, parameters)!;

        GameInstall install = GameInstall.Locate() ?? throw new InvalidOperationException("no Kenshi install found");
        object setup = Call("LoadSetup", install);
        T Setup<T>(string name) => (T)setup.GetType().GetProperty(name)!.GetValue(setup)!;
        var db = Setup<GameDatabase>("Db");
        var population = Setup<PopulationData>("Data");
        var current = check.GetField("s_current", Hidden)!;

        List<ModInfo> mods = [.. folders.Select(f => new ModInfo(Path.GetFileName(f), Path.Combine(f, Path.GetFileName(f) + ".mod"), ModSource.Local))];
        ModHost host = ModHost.Prepare(mods);
        host.EditData(db, mods.Select(m => m.Name).ToHashSet());
        host.Start(new ModHostOptions(mods, db, population, () => (World?)current.GetValue(null)));
        foreach (string notice in host.Notices) Console.Error.WriteLine("mods      " + notice);

        if (args[0] == "check")
        {
            Type optionsType = check.GetNestedType("Options", BindingFlags.NonPublic)!;
            object options = Activator.CreateInstance(optionsType, save, ticks, 4, folders)!;
            return (int)Call("Compare", options, setup, host);
        }

        // As ModCheck.Open, but keeping what the load made: a capture needs it.
        (World, LoadedSave) Open(string folder)
        {
            var game = SaveGame.Load(SaveFolder.Open(folder));
            var walk = Setup<IWalkability>("Walk");
            var systems = StandardSystems.Build(population, walk, new StandardSystemOptions
            {
                SynchronousPaths = true, Extensions = host.Simulation, Population = new PopulationSettings { Background = false },
            }).Systems;
            var world = new World(new WorldSettings { Seed = 1, Threads = 1, PublishSnapshots = false }, walk, systems);
            current.SetValue(null, world);
            LoadedSave loaded = SaveLoader.Load(world, game, population, new SaveLoadOptions { Appearances = population.Appearances });
            host.RestoreSaveData(world, game.ModData);
            if (world.Squads.Find(world.Player.Squad) is { Leader.IsNone: false } squad)
                world.Commands.Enqueue(new FocusCommand(world.Characters.Previous[squad.Leader.Slot].Position) { Tick = world.Tick });
            return (world, loaded);
        }

        var (world, loaded) = Open(save);
        int at = args[0] == "reload" ? int.Parse(args[3]) : ticks;
        for (int i = 0; i < at; i++) world.RunTick();

        if (args[0] == "reload")
        {
            SaveGame captured = SaveCapture.Capture(world, population, loaded.Clock, loaded);
            host.CaptureSaveData(world, captured.ModData);
            string folder = Path.GetFullPath(args[4]);
            new SaveWriter(captured).Write(folder);
            world.Dispose();
            Console.WriteLine($"saved after {at} ticks to {folder}; mod files: {string.Join(", ", captured.ModData.Keys.Order())}");
            (world, _) = Open(folder);
            for (int i = at; i < ticks; i++) world.RunTick();
        }

        world.Dispose();
        Console.WriteLine("ran");
        return 0;
    }
}
