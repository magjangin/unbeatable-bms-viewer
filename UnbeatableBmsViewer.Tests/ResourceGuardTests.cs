using System.Text;
using AssetsTools.NET;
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
}
