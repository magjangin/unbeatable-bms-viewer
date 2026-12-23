namespace Hwa.Jackets;

/// <summary>위에서 아래로 쌓인 BGRA(알파 곱하지 않음) 그림.</summary>
public readonly record struct JacketPixels(int Width, int Height, byte[] Bgra)
{
    /// <summary>
    /// 짧은 변이 <paramref name="shortSide"/>를 넘으면 비율을 지키며 줄인다. 원본 여러 칸의 평균을 내므로 작게 줄여도 깨지지 않는다.
    /// Unity 텍스처는 아래 줄부터 들어 있어 <paramref name="bottomUp"/>이면 뒤집으면서 줄인다.
    /// </summary>
    public static JacketPixels Shrink(ReadOnlySpan<byte> src, int width, int height, int shortSide, bool bottomUp)
    {
        if (width <= 0 || height <= 0 || shortSide <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if ((long)width * height * 4 > src.Length) throw new ArgumentException("그림 크기보다 자료가 짧습니다.", nameof(src));

        int min = Math.Min(width, height);
        int w = min <= shortSide ? width : Math.Max(1, (int)((long)width * shortSide / min));
        int h = min <= shortSide ? height : Math.Max(1, (int)((long)height * shortSide / min));
        var dst = new byte[w * h * 4];

        for (int y = 0; y < h; y++)
        {
            int y0 = (int)((long)y * height / h);
            int y1 = Math.Max(y0 + 1, (int)((long)(y + 1) * height / h));
            for (int x = 0; x < w; x++)
            {
                int x0 = (int)((long)x * width / w);
                int x1 = Math.Max(x0 + 1, (int)((long)(x + 1) * width / w));
                long b = 0, g = 0, r = 0, a = 0;
                for (int sy = y0; sy < y1; sy++)
                {
                    int row = (bottomUp ? height - 1 - sy : sy) * width;
                    var line = src.Slice((row + x0) * 4, (x1 - x0) * 4);
                    for (int i = 0; i < line.Length; i += 4)
                    {
                        int alpha = line[i + 3];
                        b += line[i] * alpha;
                        g += line[i + 1] * alpha;
                        r += line[i + 2] * alpha;
                        a += alpha;
                    }
                }
                if (a == 0) continue;
                int o = (y * w + x) * 4;
                dst[o] = (byte)((b + a / 2) / a);
                dst[o + 1] = (byte)((g + a / 2) / a);
                dst[o + 2] = (byte)((r + a / 2) / a);
                dst[o + 3] = (byte)(a / ((y1 - y0) * (x1 - x0)));
            }
        }
        return new JacketPixels(w, h, dst);
    }
}
