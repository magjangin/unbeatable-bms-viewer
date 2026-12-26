using System.Globalization;
using UnbeatableBmsViewer.Parsers;
using UnbeatableBmsViewer.Services;
using Xunit;

namespace UnbeatableBmsViewer.Tests;

public sealed class BmsExportRulesTests
{
    private static string Osu(string timingPoints, string hitObjects) => $"""
        osu file format v14

        [Metadata]
        Title: Offset Test
        Version: Hard

        [TimingPoints]
        {timingPoints}

        [HitObjects]
        {hitObjects}
        """;

    [Fact]
    public void Export_WritesFirstTimingPointAsNegativeEditorOffset_AndOffsetIsConstantForEveryNote()
    {
        // 첫 타이밍 포인트 1234ms(120 BPM), 3234ms에 150 BPM
        var chart = OsuBeatmapParser.Parse("song", "Hard", Osu(
            "1234,500,4,2,0,100,1,0\n3234,400,4,2,0,100,1,0",
            "0,192,1234,1,0,0:0:0:0:\n0,192,1734,1,0,0:0:0:0:\n0,192,3634,1,0,0:0:0:0:"));
        var result = BmsExporter.Export(chart);

        Assert.Contains("#BMSEDITER_OFFSET -1234" + Environment.NewLine, result.Text);
        var changes = chart.BpmEvents.Skip(1).Select(b => (b.MeasureBeat, b.Bpm)).ToList();
        foreach (var n in chart.Notes)
            Assert.Equal(result.OffsetMs / 1000.0, BmsExporter.ChartSecondsAt(chart.InitialBpm, changes, n.MeasureBeat) - n.TimeSec, 6);
        // 첫 노트는 0마디 첫 칸
        Assert.Equal(0.0, BmsTestReader.Events(result.Text, "16")[0].Beat, 9);
    }

    [Fact]
    public void Export_ShiftsNotesBeforeFirstTimingPoint()
    {
        var chart = OsuBeatmapParser.Parse("song", "Hard", Osu(
            "1234,500,4,2,0,100,1,0",
            "0,192,234,1,0,0:0:0:0:\n0,192,1234,1,0,0:0:0:0:"));
        var result = BmsExporter.Export(chart);

        // 234ms 노트는 -0.5박 → 1마디(2초) 밀어 담고, 0마디 = 오디오 -0.766초
        Assert.Contains("#BMSEDITER_OFFSET 766" + Environment.NewLine, result.Text);
        Assert.Equal([0.5, 1.0], BmsTestReader.Events(result.Text, "16").Select(e => Math.Round(e.Beat, 6)).ToArray());
    }

    [Fact]
    public void Export_KeepsHoldEndWhenNextHoldStartsOnSameTick()
    {
        var chart = OsuBeatmapParser.Parse("song", "Hard", Osu(
            "0,500,4,2,0,100,1,0",
            "0,192,0,128,0,1000:0:0:0:0:\n0,192,1000,128,0,2000:0:0:0:0:"));
        var result = BmsExporter.Export(chart);
        var events = BmsTestReader.Events(result.Text, "16");

        Assert.Equal(0, result.MergedNotes);
        Assert.Equal(["04", "05", "04", "05"], events.Select(e => e.Code).ToArray());
        Assert.Equal(0.5, events[1].Beat, 6);
        Assert.InRange(events[2].Beat - 0.5, 1e-9, 1.0 / 768 + 1e-9);
    }

    [Fact]
    public void Export_KeepsSimultaneousNotesAndReportsOnlyWhatDoesNotFit()
    {
        static BmsExportResult Run(int count) => BmsExporter.Export(OsuBeatmapParser.Parse("song", "Hard", Osu(
            "0,500,4,2,0,100,1,0",
            string.Join('\n', Enumerable.Repeat("0,192,500,1,0,0:0:0:0:", count)))));

        Assert.Equal(0, Run(5).MergedNotes); // 두 번째부터는 1/768마디 간격의 옆 칸 (3칸까지)
        var result = Run(8);
        Assert.Equal(1, result.MergedNotes);
        Assert.Contains("1개 노트가 겹쳐 합쳐졌습니다", result.WarningText);
    }

    [Theory]
    [InlineData("Hard?", "Hard_")]
    [InlineData("Expert ", "Expert")]
    [InlineData("PRN", "_PRN")]
    [InlineData("CONIN$", "_CONIN$")]
    [InlineData("conout$.bms", "_conout$.bms")]
    [InlineData("bad\u007fname", "bad_name")]
    [InlineData("..", "fallback")]
    public void Sanitize_ProducesWindowsSafeNames(string input, string expected)
    {
        Assert.Equal(expected, FileNameSanitizer.Sanitize(input, "fallback"));
    }

    [Fact]
    public void MakeUniqueFileName_DeduplicatesDifficultyNames()
    {
        var used = FileNameSanitizer.CreateNameSet();
        Assert.Equal("Hard.bms", FileNameSanitizer.MakeUniqueFileName("Hard", ".bms", used));
        Assert.Equal("Hard (2).bms", FileNameSanitizer.MakeUniqueFileName("Hard", ".bms", used));
        Assert.Equal("Hard (3).bms", FileNameSanitizer.MakeUniqueFileName("Hard", ".bms", used));
    }
}

internal static class BmsTestReader
{
    public static List<(double Beat, string Code)> Events(string bms, string channel)
    {
        var list = new List<(double Beat, string Code)>();
        foreach (var raw in bms.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length < 8 || line[0] != '#' || line[6] != ':' || line.Substring(4, 2) != channel) continue;
            if (!int.TryParse(line.AsSpan(1, 3), NumberStyles.None, CultureInfo.InvariantCulture, out int measure)) continue;
            string data = line[7..];
            int count = data.Length / 2;
            for (int i = 0; i < count; i++)
            {
                string code = data.Substring(i * 2, 2);
                if (code != "00")
                    list.Add((measure + (double)i / count, code));
            }
        }
        return list.OrderBy(e => e.Beat).ToList();
    }
}
