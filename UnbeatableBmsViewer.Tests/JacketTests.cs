using System.Text;
using Hwa.Jackets;
using Xunit;

namespace UnbeatableBmsViewer.Tests;

/// <summary>곡 목록 자켓(<c>Jackets/</c>)의 규칙. BMS 뷰어들이 같은 파일을 쓴다.</summary>
public sealed class JacketTests
{
    private static byte[] Pixel(byte b, byte g, byte r, byte a) => [b, g, r, a];

    [Fact]
    public void Shrink_FlipsUnityRowsAndKeepsSmallImages()
    {
        byte[] source = [.. Pixel(1, 2, 3, 255), .. Pixel(4, 5, 6, 255)]; // 1x2, 아래 줄부터

        var result = JacketPixels.Shrink(source, 1, 2, 112, bottomUp: true);

        Assert.Equal((1, 2), (result.Width, result.Height));
        Assert.Equal([.. Pixel(4, 5, 6, 255), .. Pixel(1, 2, 3, 255)], result.Bgra);
    }

    [Fact]
    public void Shrink_AveragesPixelsWithoutLeakingTransparentColor()
    {
        byte[] source = [.. Pixel(200, 100, 50, 255), .. Pixel(0, 255, 0, 0), .. Pixel(200, 100, 50, 255), .. Pixel(0, 255, 0, 0)];

        var result = JacketPixels.Shrink(source, 2, 2, 1, bottomUp: false);

        Assert.Equal(Pixel(200, 100, 50, 127), result.Bgra); // 투명한 칸의 초록이 섞이지 않는다.
    }

    [Theory]
    [InlineData(1920, 1080, 199, 112)]
    [InlineData(500, 1000, 112, 224)]
    [InlineData(100, 90, 100, 90)]
    public void Shrink_KeepsAspectRatio(int width, int height, int expectedWidth, int expectedHeight)
    {
        var result = JacketPixels.Shrink(new byte[width * height * 4], width, height, 112, bottomUp: true);

        Assert.Equal((expectedWidth, expectedHeight), (result.Width, result.Height));
    }

    [Fact]
    public void Shrink_RejectsTruncatedData() =>
        Assert.Throws<ArgumentException>(() => JacketPixels.Shrink(new byte[15], 2, 2, 1, bottomUp: false));

    [Fact]
    public void Queue_TakesNewestFirstAndOneWorkerPerFile()
    {
        var queue = new JacketQueue(maxPending: 10);
        queue.Push(new JacketRef("a", "1"));
        queue.Push(new JacketRef("b", "1"));
        queue.Push(new JacketRef("b", "2"));
        string? first = null, second = null;

        Assert.True(queue.TryTake(ref first, out var key1));
        Assert.True(queue.TryTake(ref second, out var key2));

        Assert.Equal(new JacketRef("b", "2"), key1);
        Assert.Equal(new JacketRef("a", "1"), key2); // b는 첫 작업자가 잡고 있다.
        Assert.False(queue.TryTake(ref second, out _));
        Assert.Null(second);
        Assert.True(queue.TryTake(ref first, out var key3));
        Assert.Equal(new JacketRef("b", "1"), key3);
    }

    [Fact]
    public void Queue_DropsOldestWhenFullAndMovesRepeatsToFront()
    {
        var queue = new JacketQueue(maxPending: 2);
        queue.Push(new JacketRef("a", "old"));
        queue.Push(new JacketRef("a", "1"));
        queue.Push(new JacketRef("a", "2"));
        queue.Push(new JacketRef("a", "1"));
        string? held = null;
        var taken = new List<string>();
        while (queue.TryTake(ref held, out var key)) taken.Add(key.Asset);

        Assert.Equal(["1", "2"], taken);
    }

    [Fact]
    public void Cache_NameChangesWhenGameFileChangesAndOldFilesArePruned()
    {
        string root = Directory.CreateTempSubdirectory("jacket-cache-").FullName;
        try
        {
            string game = Path.Combine(root, "game.bundle");
            File.WriteAllText(game, "v1");
            string before = JacketLoader.CachePath(root, new JacketRef(game, "cover"));
            Assert.Equal(before, JacketLoader.CachePath(root, new JacketRef(game.ToUpperInvariant(), "cover")));
            Assert.NotEqual(before, JacketLoader.CachePath(root, new JacketRef(game, "other")));
            File.WriteAllText(game, "v2 bigger");
            Assert.NotEqual(before, JacketLoader.CachePath(root, new JacketRef(game, "cover")));

            for (int i = 0; i < 5; i++)
            {
                string file = Path.Combine(root, $"{i}.png");
                File.WriteAllText(file, "x");
                File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 1 + i, 0, 0, 0, DateTimeKind.Utc));
            }
            JacketLoader.PruneCache(root, keep: 2);
            Assert.Equal(["3.png", "4.png"], Directory.GetFiles(root, "*.png").Select(f => Path.GetFileName(f)!).Order());
            Assert.True(File.Exists(game));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void BehaviourReader_ReadsAlignedValuesAndRejectsBrokenLengths()
    {
        byte[] data = new BehaviourBytes().Text("가나").Int(7).Pointer(1, -5).ToArray();
        var reader = new BehaviourReader(data);

        Assert.Equal("가나", reader.Text());
        Assert.Equal(7, reader.Int());
        Assert.Equal((1, -5L), reader.Pointer());
        Assert.Equal(0, reader.Remaining);

        Assert.Throws<InvalidDataException>(() => new BehaviourReader(new BehaviourBytes().Int(999).ToArray()).Text());
        Assert.Throws<InvalidDataException>(() => new BehaviourReader(new BehaviourBytes().Int(-1).ToArray()).Count());
    }
}

/// <summary>시험용 MonoBehaviour 바이트를 만든다.</summary>
internal sealed class BehaviourBytes
{
    private readonly List<byte> _bytes = [];

    public BehaviourBytes Int(int value)
    {
        _bytes.AddRange(BitConverter.GetBytes(value));
        return this;
    }

    public BehaviourBytes Text(string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        Int(utf8.Length);
        _bytes.AddRange(utf8);
        while (_bytes.Count % 4 != 0) _bytes.Add(0);
        return this;
    }

    public BehaviourBytes Pointer(int file, long pathId)
    {
        Int(file);
        _bytes.AddRange(BitConverter.GetBytes(pathId));
        return this;
    }

    public byte[] ToArray() => _bytes.ToArray();
}
