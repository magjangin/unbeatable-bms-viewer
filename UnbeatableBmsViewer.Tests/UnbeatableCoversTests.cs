using UnbeatableBmsViewer.Services;
using Xunit;

namespace UnbeatableBmsViewer.Tests;

public sealed class UnbeatableCoversTests
{
    private static void Song(BehaviourBytes data, long[] beatmaps, (int File, long Id) cover, string artist)
    {
        data.Text("song").Text("scene").Int(0).Int(beatmaps.Length);
        foreach (long id in beatmaps) data.Pointer(0, id).Text("Hard");
        data.Int(1).Int(1).Int(0).Pointer(cover.File, cover.Id).Text(artist)
            .Pointer(0, 0).Pointer(0, 0).Int(0).Text("").Text("1.0");
    }

    [Fact]
    public void Parse_PairsBeatmapsWithCover()
    {
        var data = new BehaviourBytes().Text("BeatmapIndex").Int(3);
        Song(data, [11, 12], (0, 99), "그린 사람");
        Song(data, [21], (0, 0), "");   // 자켓이 없는 곡
        Song(data, [31, 0], (0, 77), "");

        var covers = UnbeatableCovers.Parse(data.ToArray());

        Assert.Equal(3, covers.Count);
        Assert.Equal("song", covers[0].Name);
        Assert.Equal([11L, 12L], covers[0].Beatmaps);
        Assert.Equal((99L, "그린 사람"), (covers[0].Cover, covers[0].Artist));
        Assert.Equal([21L], covers[1].Beatmaps); // 자켓이 없어도 음원 짝은 쓴다
        Assert.Equal(0L, covers[1].Cover);
        Assert.Equal([31L], covers[2].Beatmaps);
        Assert.Null(covers[2].Artist);
    }

    [Fact]
    public void Parse_RejectsShiftedData() =>
        Assert.Throws<InvalidDataException>(() => UnbeatableCovers.Parse(new BehaviourBytes().Text("BeatmapIndex").Int(1).Int(123456).ToArray()));
}
