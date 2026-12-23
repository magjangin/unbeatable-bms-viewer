using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Hwa.Jackets;

/// <summary>
/// 곡 목록의 자켓을 화면에 보이는 것부터 뒤에서 읽는다. 줄인 그림을 사용자 폴더에 남겨 두어 다음 실행 때는 바로 나온다.
/// 할 일이 없으면 작업자가 모두 끝나고 게임 파일도 닫힌다.
/// </summary>
public sealed class JacketLoader : IDisposable
{
    /// <summary>목록 칸(56)을 2배 화면에서도 또렷하게 채우는 크기.</summary>
    public const int ShortSide = 112;

    private const int MaxWorkers = 2;
    private const int MaxInMemory = 512;
    private const int MaxOnDisk = 4000;

    /// <summary>창이 쓰는 로더. <see cref="JacketThumb"/>가 여기서 그림을 받는다.</summary>
    public static JacketLoader? Current { get; private set; }

    private readonly JacketQueue _queue = new(maxPending: 128);
    private readonly string _cacheDir;
    private readonly object _gate = new();
    private int _workers;
    private volatile bool _disposed;

    // 아래 둘은 화면 스레드에서만 만진다. 화면에 걸린 그림일 수 있어 버릴 때 직접 Dispose하지 않는다.
    private readonly Dictionary<JacketRef, Bitmap?> _ready = [];
    private readonly Queue<JacketRef> _order = new();

    public event Action<JacketRef, Bitmap?>? Loaded;

    public JacketLoader(string app, string? cacheRoot = null)
    {
        cacheRoot ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hwa-bms-viewer", "jackets");
        _cacheDir = Path.Combine(cacheRoot, app);
        Current = this;
        _ = Task.Run(() => PruneCache(_cacheDir, MaxOnDisk));
    }

    public bool TryGet(JacketRef key, out Bitmap? bitmap) => _ready.TryGetValue(key, out bitmap);

    public void Request(JacketRef key)
    {
        if (_disposed) return;
        _queue.Push(key);
        lock (_gate)
        {
            if (_workers >= MaxWorkers) return;
            _workers++;
        }
        _ = Task.Run(Work);
    }

    private void Work()
    {
        UnityAssetFile? file = null;
        string? held = null, opened = null;
        while (true)
        {
            JacketRef key;
            // 비었는지 보는 것과 작업자 수를 줄이는 것을 함께 해야, 그 사이에 들어온 요청이 남겨지지 않는다.
            lock (_gate)
            {
                if (_disposed || !_queue.TryTake(ref held, out key))
                {
                    _workers--;
                    break;
                }
            }

            Bitmap? bitmap = null;
            try
            {
                string cached = CachePath(_cacheDir, key);
                bitmap = TryReadCache(cached);
                if (bitmap == null)
                {
                    if (!string.Equals(opened, key.File, StringComparison.OrdinalIgnoreCase))
                    {
                        file?.Dispose();
                        file = null;
                        opened = null;
                        file = new UnityAssetFile(key.File);
                        opened = key.File;
                    }
                    if (file!.Read(key.Asset, ShortSide) is { } pixels)
                    {
                        bitmap = ToBitmap(pixels);
                        SaveCache(cached, bitmap);
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[JacketLoader] {Path.GetFileName(key.File)} {key.Asset}: {ex.Message}");
            }
            Dispatcher.UIThread.Post(() => Finish(key, bitmap), DispatcherPriority.Background);
        }
        file?.Dispose();
    }

    private void Finish(JacketRef key, Bitmap? bitmap)
    {
        if (_disposed)
        {
            bitmap?.Dispose();
            return;
        }
        if (!_ready.ContainsKey(key))
        {
            _order.Enqueue(key);
            if (_order.Count > MaxInMemory) _ready.Remove(_order.Dequeue());
        }
        _ready[key] = bitmap;
        Loaded?.Invoke(key, bitmap);
    }

    public static Bitmap ToBitmap(JacketPixels pixels)
    {
        var bitmap = new WriteableBitmap(new PixelSize(pixels.Width, pixels.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using var frame = bitmap.Lock();
        int stride = pixels.Width * 4;
        for (int y = 0; y < pixels.Height; y++)
            Marshal.Copy(pixels.Bgra, y * stride, frame.Address + y * frame.RowBytes, stride);
        return bitmap;
    }

    /// <summary>게임이 업데이트되어 파일이 바뀌면 이름도 달라져 새로 읽는다.</summary>
    public static string CachePath(string dir, JacketRef key)
    {
        var info = new FileInfo(key.File);
        string id = $"{ShortSide}|{key.File.ToUpperInvariant()}|{(info.Exists ? info.Length : 0)}|{(info.Exists ? info.LastWriteTimeUtc.Ticks : 0)}|{key.Asset}";
        return Path.Combine(dir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)), 0, 16) + ".png");
    }

    private static Bitmap? TryReadCache(string path)
    {
        try
        {
            return File.Exists(path) ? new Bitmap(path) : null;
        }
        catch
        {
            return null; // 쓰다 만 파일. 다시 읽어 덮어쓴다.
        }
    }

    private static void SaveCache(string path, Bitmap bitmap)
    {
        string temp = path + "." + Environment.CurrentManagedThreadId + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = File.Create(temp)) bitmap.Save(stream, new PngBitmapEncoderOptions());
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(temp);
            Trace.WriteLine($"[JacketLoader] 캐시 저장 실패: {ex.Message}"); // 다음에 다시 읽으면 되므로 넘어간다.
        }
        catch
        {
            TryDeleteFile(temp);
            throw;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[JacketLoader] 임시 파일 삭제 실패: {ex.Message}");
        }
    }

    /// <summary>오래 쓴 캐시가 끝없이 늘지 않게 오래된 것부터 지운다.</summary>
    public static void PruneCache(string dir, int keep)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var dirInfo = new DirectoryInfo(dir);
            var files = dirInfo.GetFiles("*.png");
            foreach (var old in files.OrderByDescending(f => f.LastWriteTimeUtc).Skip(keep)) old.Delete();

            // 비정상 종료로 남은 오래된 임시 파일 정리
            var cutoff = DateTime.UtcNow.AddMinutes(-10);
            foreach (var tmp in dirInfo.GetFiles("*.tmp"))
            {
                if (tmp.LastWriteTimeUtc < cutoff) tmp.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[JacketLoader] 캐시 정리 실패: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _queue.Clear();
        if (ReferenceEquals(Current, this)) Current = null;
        if (Dispatcher.UIThread.CheckAccess())
        {
            _ready.Clear();
            _order.Clear();
        }
    }
}
