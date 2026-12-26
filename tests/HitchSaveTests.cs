using System.Numerics;
using Xunit;

namespace MeitouTowing.Tests;

public class HitchSaveTests
{
    private static readonly SavedHitch[] Two =
    [
        new(0, 1, new(10, 20), new(10, 19.5f), true),
        new(4, 2, Vector2.Zero, Vector2.Zero, false),
    ];

    private static byte[] Written(IReadOnlyList<SavedHitch> hitches)
    {
        var stream = new MemoryStream();
        HitchSave.Write(stream, hitches);
        return stream.ToArray();
    }

    [Fact]
    public void ReadsBackWhatItWrote() => Assert.Equal(Two, HitchSave.Read(new MemoryStream(Written(Two))));

    [Fact]
    public void ACutShortFileGivesTheWholeRows() => Assert.Equal(Two[..1], HitchSave.Read(new MemoryStream(Written(Two)[..^3])));

    [Fact]
    public void AnUnknownVersionGivesNothing()
    {
        byte[] bytes = Written(Two);
        bytes[0] = 99;
        Assert.Empty(HitchSave.Read(new MemoryStream(bytes)));
    }
}
