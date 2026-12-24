using System.Text;
using UnbeatableBmsViewer.Models;
using UnbeatableBmsViewer.Services;
using Xunit;

namespace UnbeatableBmsViewer.Tests;

public sealed class FmodSoundTableTests
{
    private static byte[] Chunk(string tag, params byte[][] parts)
    {
        byte[] body = parts.SelectMany(p => p).ToArray();
        return [.. Encoding.ASCII.GetBytes(tag), .. BitConverter.GetBytes(body.Length), .. body, .. new byte[body.Length & 1]];
    }

    /// <summary>샘플마다 자료 16바이트씩인 뱅크. 샘플 이름은 모두 "audio"다.</summary>
    private static byte[] Bank(string[] keys, int[] numbers)
    {
        int count = keys.Length;
        var fsb = new List<byte>();
        fsb.AddRange("FSB5"u8.ToArray());
        foreach (int v in new[] { 1, count, count * 8, 0, count * 16 }) fsb.AddRange(BitConverter.GetBytes(v));
        fsb.AddRange(new byte[60 - fsb.Count]);
        for (int i = 0; i < count; i++) fsb.AddRange(BitConverter.GetBytes((ulong)i << 6));
        for (int i = 0; i < count; i++) fsb.AddRange(Enumerable.Repeat((byte)(i + 1), 16));

        var sorted = keys.Zip(numbers).OrderBy(k => FmodSoundTable.HashKey(k.First)).ToList();
        byte[] table =
        [
            .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(1), .. BitConverter.GetBytes((ushort)count),
            .. sorted.SelectMany(k => BitConverter.GetBytes(FmodSoundTable.HashKey(k.First))),
            .. BitConverter.GetBytes((ushort)count), .. sorted.SelectMany(k => BitConverter.GetBytes(k.Second)[..3]), 4, 0, 0, 0,
        ];
        byte[] Build(int offset) => Chunk("RIFF", "FEV "u8.ToArray(), Chunk("FMT ", new byte[8]),
            Chunk("LIST", "PROJ"u8.ToArray(), Chunk("LIST", "EVTS"u8.ToArray(), new byte[7]),
                Chunk("SNDH", [5, 0, 8, 0], new byte[8], BitConverter.GetBytes(offset), BitConverter.GetBytes(fsb.Count)), Chunk("STBL", table)),
            Chunk("SND ", new byte[6], fsb.ToArray()));
        return Build(Build(0).AsSpan().IndexOf("FSB5"u8));
    }

    [Theory] // 게임의 Master.bank와 DLC 뱅크 표에 실제로 있는 값
    [InlineData("RETUNED AC", 0x35b88a73068e13e9)]
    [InlineData("Familiar", 0x2864b364345113cb)]
    [InlineData("NO SIGNAL postergirlxoxo VIP", 0x62711a227c81f9a3)]
    [InlineData("ch4_dream1", 0x684a12f990733f06)]
    public void HashKey_MatchesGameTable(string key, ulong hash) => Assert.Equal(hash, FmodSoundTable.HashKey(key));

    [Fact]
    public void Find_PicksSampleByGameNameNotOrder()
    {
        using var stream = new MemoryStream(Bank(["apb", "Stolen", "brawl 2"], [2, 0, 1]));
        var table = FmodSoundTable.Open(stream)!;

        Assert.Equal((2, 16L), table.Find("apb"));
        Assert.Equal((0, 16L), table.Find("Stolen"));
        Assert.Null(table.Find("stolen")); // 게임도 대소문자를 가린다
        byte[] sample = table.ReadSample(2, 16);
        Assert.Equal(Enumerable.Repeat((byte)3, 16), sample[^16..]);
        Assert.Equal(1, BitConverter.ToInt32(sample, 8));
        Assert.Equal(60 + 8 + 16, sample.Length);
        Assert.Equal(0UL, BitConverter.ToUInt64(sample, 60)); // 자료 위치는 처음으로
    }

    [Fact]
    public void Open_IgnoresOtherFilesAndRejectsTruncatedBank()
    {
        using var other = new MemoryStream(new byte[64]);
        Assert.Null(FmodSoundTable.Open(other));
        byte[] bank = Bank(["apb"], [0]);
        using var cut = new MemoryStream(bank[..^20]);
        Assert.ThrowsAny<Exception>(() => FmodSoundTable.Open(cut));
    }

    [Theory]
    [InlineData("audio.mp3", "")]
    [InlineData("Audio.wav", "")]
    [InlineData("harmassault.wav", "harmassault")]
    [InlineData(null, "")]
    public void AudioStemKey_IgnoresGenericNames(string? file, string key) => Assert.Equal(key, UnbeatableScanner.AudioStemKey(file));

    [Fact]
    public void SoundKeys_MostUsedFirst()
    {
        ChartSlot Slot(string? key) => new("n", "Hard", "f", false, 1, "") { SoundKey = key };
        var song = new SongEntry("id", "t", "a", "", [Slot("bad"), Slot(null), Slot("good"), Slot("good")]);
        Assert.Equal(["good", "bad"], song.SoundKeys);
    }
}
