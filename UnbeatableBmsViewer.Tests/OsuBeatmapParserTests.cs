using UnbeatableBmsViewer.Parsers;
using UnbeatableBmsViewer.Services;
using Xunit;

namespace UnbeatableBmsViewer.Tests;

public sealed class OsuBeatmapParserTests
{
    private const string SampleOsu = """
        osu file format v14

        [General]
        AudioFilename: waiting.ogg

        [Metadata]
        Title: Waiting
        Artist: Peak Divide
        Version: Hard

        [TimingPoints]
        0,500,4,1,0,100,1,0

        [HitObjects]
        64,192,500,1,0,0:0:0:0:
        320,192,1000,1,0,0:0:0:0:
        """;

    [Fact]
    public void ParseHeader_ExtractsMetadata()
    {
        var header = OsuBeatmapParser.ParseHeader(SampleOsu, "fallback");

        Assert.Equal("Waiting", header.Title);
        Assert.Equal("Peak Divide", header.Artist);
        Assert.Equal("Hard", header.Version);
        Assert.Equal("waiting.ogg", header.AudioFilename);
    }

    [Fact]
    public void ParseAndExport_ProducesValidBms()
    {
        var chart = OsuBeatmapParser.Parse("waiting", "Hard", SampleOsu);

        Assert.Equal(120.0, chart.InitialBpm, 1);
        Assert.True(chart.Notes.Count >= 2);

        var bms = BmsExporter.ToBms(chart);
        Assert.Contains("#TITLE Waiting", bms);
        Assert.Contains("#BPM 120", bms);
    }

    [Fact]
    public void Parse_PreservesFileOrderForSimultaneousTimingPoints()
    {
        const string osu = """
            osu file format v14

            [Metadata]
            Title: Same Time
            Version: Hard

            [TimingPoints]
            0,500,4,1,0,100,1,0
            1000,500,4,1,0,100,1,0
            1000,400,4,1,0,100,1,0

            [HitObjects]
            64,192,1400,1,0,0:0:0:0:
            """;

        var chart = OsuBeatmapParser.Parse("same", "Hard", osu);

        Assert.Equal(3, chart.BpmEvents.Count);
        Assert.Equal(120.0, chart.BpmEvents[1].Bpm, 6);
        Assert.Equal(150.0, chart.BpmEvents[2].Bpm, 6);
        // 1000ms(0.5마디) 이후 400ms 구간은 마지막 타이밍 포인트인 150 BPM 기준 0.25마디
        Assert.Equal(0.75, chart.Notes[0].MeasureBeat, 6);
    }
}
