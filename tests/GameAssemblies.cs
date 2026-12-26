using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace MeitouTowing.Tests;

internal static class GameAssemblies
{
    [ModuleInitializer]
    internal static void Install()
    {
        string folder = typeof(GameAssemblies).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .First(a => a.Key == "MeitouGameDir").Value!;
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            Path.Combine(folder, name.Name + ".dll") is var path && File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
    }
}
