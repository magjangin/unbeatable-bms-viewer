using System.Buffers.Binary;
using System.Text;
using AssetsTools.NET;
using UnbeatableBmsViewer.Models;
using UnbeatableBmsViewer.Parsers;
using UnbeatableBmsViewer.Services;
using Xunit;

namespace UnbeatableBmsViewer.Tests;

public sealed class ResourceGuardTests
{
    // [nameLen][name][pad to 4][scriptLen][script]
    private static byte[] TextAsset(string name, byte[] script, int? nameLenOverride = null, int? scriptLenOverride = null)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);
        w.Write(nameLenOverride ?? nameBytes.Length);
        w.Write(nameBytes);
        while (ms.Position % 4 != 0) w.Write((byte)0);
        w.Write(scriptLenOverride ?? script.Length);
        w.Write(script);
        return ms.ToArray();
    }

    private static bool Read(byte[] data, long start, long byteSize, out string? name, out byte[]? bytes)
    {
        using var reader = new AssetsFileReader(new MemoryStream(data));
        return UnbeatableScanner.TryReadTextAssetPayload(reader, start, byteSize, out name, out bytes);
    }

    [Fact]
    public void ReadsWellFormedTextAsset()
    {
        byte[] script = Encoding.UTF8.GetBytes("osu file format v14");
        byte[] data = TextAsset("chart", script);

        Assert.True(Read(data, 0, data.Length, out var name, out var bytes));
        Assert.Equal("chart", name);
        Assert.Equal(script, bytes);
    }

    [Fact]
    public void ZeroByteSizeReadsToEndOfStream()
    {
        byte[] data = TextAsset("a", [1, 2, 3]);
        Assert.True(Read(data, 0, 0, out _, out var bytes));
        Assert.Equal(new byte[] { 1, 2, 3 }, bytes);
    }

    [Fact]
    public void RejectsNegativeNameLength()
    {
        byte[] data = TextAsset("chart", [1, 2, 3], nameLenOverride: -1);
        Assert.False(Read(data, 0, data.Length, out _, out _));
    }

    [Fact]
    public void RejectsScriptLengthPastAssetEnd()
    {
        byte[] data = TextAsset("chart", [1, 2, 3], scriptLenOverride: 100);
        Assert.False(Read(data, 0, data.Length, out _, out _));
    }

    [Fact]
    public void RejectsScriptLengthAboveCapBeforeAllocating()
    {
        byte[] data = TextAsset("chart", [1, 2, 3], scriptLenOverride: UnbeatableScanner.MaxTextAssetScriptBytes + 1);
        Assert.False(Read(data, 0, data.Length, out _, out _));
    }

    [Fact]
    public void RejectsScriptThatCrossesDeclaredAssetSize()
    {
        byte[] data = TextAsset("chart", [1, 2, 3, 4, 5, 6, 7, 8]);
        // 선언된 에셋 크기가 스크립트 끝보다 짧으면 다음 에셋 영역을 읽지 않는다.
        Assert.False(Read(data, 0, data.Length - 4, out _, out _));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10_000)]
    public void RejectsAssetStartOutsideStream(long start)
    {
        byte[] data = TextAsset("chart", [1, 2, 3]);
        Assert.False(Read(data, start, 0, out _, out _));
    }

    [Fact]
    public void ScanCollectsUnreadableFilesInsteadOfHidingThem()
    {
        string root = Path.Combine(Path.GetTempPath(), "unbeatable-scan-" + Guid.NewGuid().ToString("N"));
        try
        {
            string data = Path.Combine(root, "UNBEATABLE_Data");
            Directory.CreateDirectory(Path.Combine(data, "StreamingAssets", "DLC"));
            File.WriteAllBytes(Path.Combine(data, "StreamingAssets", "DLC", "broken.dlc"), Encoding.ASCII.GetBytes("not a unity bundle"));

            var failures = new List<string>();
            var songs = UnbeatableScanner.ScanSongs(root, failures);

            Assert.Empty(songs);
            Assert.Single(failures);
            Assert.StartsWith("broken.dlc: ", failures[0]);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ScanSummaryMentionsFailures()
    {
        Assert.Equal("3곡 발견", UnbeatableScanner.FormatScanSummary(3, []));
        Assert.Equal("3곡 발견 — 읽지 못한 파일 1개: a.dlc: bad", UnbeatableScanner.FormatScanSummary(3, ["a.dlc: bad"]));
        Assert.Equal("0곡 발견 — 읽지 못한 파일 2개 (첫 번째: a.dlc: bad)", UnbeatableScanner.FormatScanSummary(0, ["a.dlc: bad", "b.dlc: bad"]));
    }

    private static byte[] MakeFsb5Header(uint version, uint numSamples, uint sampleHeadersSize, uint nameTableSize, uint dataSize)
    {
        byte[] hdr = new byte[24];
        Encoding.ASCII.GetBytes("FSB5").CopyTo(hdr, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(4, 4), version);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(8, 4), numSamples);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(12, 4), sampleHeadersSize);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(16, 4), nameTableSize);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(20, 4), dataSize);
        return hdr;
    }

    [Fact]
    public void Fsb5Header_AcceptsValidV1AndRejectsInvalidOrOutOfBounds()
    {
        byte[] valid = MakeFsb5Header(version: 1, numSamples: 2, sampleHeadersSize: 16, nameTableSize: 8, dataSize: 100);
        Assert.True(UnbeatableScanner.TryReadFsb5Length(valid, 184, out long len));
        Assert.Equal(184, len);
        Assert.False(UnbeatableScanner.TryReadFsb5Length(valid, 183, out _));

        byte[] badVer = MakeFsb5Header(version: 2, numSamples: 1, sampleHeadersSize: 8, nameTableSize: 0, dataSize: 16);
        Assert.False(UnbeatableScanner.TryReadFsb5Length(badVer, 1024, out _));

        byte[] zeroSamples = MakeFsb5Header(version: 1, numSamples: 0, sampleHeadersSize: 0, nameTableSize: 0, dataSize: 16);
        Assert.False(UnbeatableScanner.TryReadFsb5Length(zeroSamples, 1024, out _));

        byte[] huge = MakeFsb5Header(version: 1, numSamples: 1, sampleHeadersSize: uint.MaxValue, nameTableSize: uint.MaxValue, dataSize: uint.MaxValue);
        Assert.False(UnbeatableScanner.TryReadFsb5Length(huge, long.MaxValue, out _));
    }

    [Fact]
    public void Parser_IgnoresOverflowBpmAndExtremeX_AndKeepsTitleUnicode()
    {
        const string osu = """
            osu file format v14

            [Metadata]
            TitleUnicode: fallback
            Title: AsciiTitle
            Version: Hard

            [TimingPoints]
            0,1e-305,4,1,0,100,1,0
            0,500,4,1,0,100,1,0

            [HitObjects]
            1e20,192,500,1,0,0:0:0:0:
            """;

        var chart = OsuBeatmapParser.Parse("fallback", "Hard", osu);
        Assert.Equal("fallback", chart.Title);
        Assert.Equal(120.0, chart.InitialBpm, 6);
        Assert.Single(chart.Notes);
        Assert.True(double.IsFinite(chart.Notes[0].MeasureBeat));
        Assert.Equal(2, chart.Notes[0].HeightIndex); // clamped to lane 6 (Mid)
    }

    [Fact]
    public void EventGrid_RejectsNonFiniteAndExcessiveMeasures()
    {
        var grid = new BmsEventGrid();
        Assert.False(grid.PlaceTap(double.NaN, "16", "01"));
        Assert.False(grid.PlaceTap(double.PositiveInfinity, "16", "01"));
        Assert.False(grid.PlaceTap(BmsEventGrid.MaxMeasure + 1.0, "16", "01"));
        Assert.Equal(3, grid.MergedCount);
    }

    [Fact]
    public void Exporter_SkipsBpmThatRoundsToZero()
    {
        var chart = new ParsedChart(
            "song", "Title", "Artist", "Hard", 120.0, 2.0,
            [new ParsedNote(0.0, 0.0, 0.0, 0.0, 0, 0, "Default")],
            [new BpmEvent(0.0, 0.0, 120.0), new BpmEvent(1.0, 0.5, 0.0001)],
            "");

        var result = BmsExporter.Export(chart);
        Assert.DoesNotContain("#BPM01", result.Text);
        Assert.Contains("유효하지 않은 BPM 변경 1개", result.WarningText);
    }

    [Fact]
    public void Sanitize_DoesNotSplitTrailingSurrogatePair()
    {
        string input = new string('a', 119) + "🎵"; // 119 + 2 UTF-16 code units = 121
        string sanitized = FileNameSanitizer.Sanitize(input);
        Assert.Equal(119, sanitized.Length);
        Assert.False(char.IsHighSurrogate(sanitized[^1]));
    }
}
