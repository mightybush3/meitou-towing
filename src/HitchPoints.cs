using System.Numerics;

namespace MeitouTowing;

/// <summary>Where the drawbar's two ends are, in each vehicle's own space, by definition id.</summary>
public static class HitchPoints
{
    /// <summary>The runabout's tail: 8 behind its rear axle. Not for one with a rear module.</summary>
    private static readonly Dictionary<string, Vector3> Tow = new() { ["mv-runabout"] = new(0, -2, -19) };

    /// <summary>The trailer's eye: the drawbar is 17.5 long from there to the axle.</summary>
    private static readonly Dictionary<string, Vector3> Eye = new() { [Trailer.Id] = new(0, -2, 16) };

    public static bool TryTow(string definition, out Vector3 point) => Tow.TryGetValue(definition, out point);

    public static bool TryEye(string definition, out Vector3 point) => Eye.TryGetValue(definition, out point);
}
