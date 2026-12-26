namespace MeitouTowing;

/// <summary>
/// One saved coupling. The framework numbers vehicles afresh at each load, in the saved order, so a vehicle is saved as its
/// rank among the living ones (0 first). The hitch points of the last tick keep the damper going across the load.
/// </summary>
public readonly record struct SavedHitch(int Tower, int Trailer, System.Numerics.Vector2 LastTower, System.Numerics.Vector2 LastTrailer,
    bool HasLast);

/// <summary>The hitch table's bytes in the mod's save sidecar. Reading never throws: damaged data gives the rows read so far.</summary>
public static class HitchSave
{
    public const int Version = 1;
    private const int MaxRows = 1024;

    public static void Write(Stream stream, IReadOnlyList<SavedHitch> hitches)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Version);
        writer.Write(hitches.Count);
        foreach (SavedHitch h in hitches)
        {
            writer.Write(h.Tower);
            writer.Write(h.Trailer);
            writer.Write(h.LastTower.X);
            writer.Write(h.LastTower.Y);
            writer.Write(h.LastTrailer.X);
            writer.Write(h.LastTrailer.Y);
            writer.Write(h.HasLast);
        }
    }

    public static List<SavedHitch> Read(Stream stream)
    {
        var hitches = new List<SavedHitch>();
        try
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            if (reader.ReadInt32() != Version) return hitches;
            int count = Math.Clamp(reader.ReadInt32(), 0, MaxRows);
            for (int i = 0; i < count; i++)
                hitches.Add(new SavedHitch(reader.ReadInt32(), reader.ReadInt32(), new(reader.ReadSingle(), reader.ReadSingle()),
                    new(reader.ReadSingle(), reader.ReadSingle()), reader.ReadBoolean()));
        }
        catch (EndOfStreamException)
        {
        }

        return hitches;
    }
}
