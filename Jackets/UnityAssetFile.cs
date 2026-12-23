using System.Globalization;
using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;

namespace Hwa.Jackets;

/// <summary>
/// 자켓이나 곡 표를 꺼내려고 연 번들 또는 .assets 파일 하나. 번들을 통째로 풀지 않고 필요한 조각만 읽으므로
/// 수백 MB짜리 번들에서도 바로 한 장을 꺼낸다. 닫을 때까지만 파일을 잡는다.
/// </summary>
public sealed class UnityAssetFile : IDisposable
{
    private const long MaxImageBytes = 512L * 1024 * 1024;

    private readonly string _path;
    private readonly FileStream _stream;
    private readonly AssetsManager _am = new();
    private readonly BundleFileInstance? _bundle;
    private readonly Dictionary<string, AssetsFileInstance?> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly AssetsFileInstance _main;
    private Dictionary<string, AssetFileInfo>? _byName;

    public UnityAssetFile(string path)
    {
        _path = path;
        // 읽는 동안 게임이나 Steam 업데이트가 이 파일을 고치거나 지우지 못하게 막지 않는다.
        _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
        try
        {
            Span<byte> head = stackalloc byte[7];
            bool bundle = _stream.ReadAtLeast(head, 7, throwOnEndOfStream: false) == 7 && head.SequenceEqual("UnityFS"u8);
            _stream.Position = 0;
            if (bundle)
            {
                _bundle = _am.LoadBundleFile(_stream, path, unpackIfPacked: false);
                _main = EntryNames.Select(Entry).FirstOrDefault(x => x != null)
                    ?? throw new InvalidDataException("번들 안에 에셋 파일이 없습니다.");
            }
            else
            {
                _main = _am.LoadAssetsFile(_stream, path, loadDeps: false);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>번들 안 에셋 파일들의 이름(.resS·.resource 제외). 번들이 아니면 비어 있다.</summary>
    public IEnumerable<string> EntryNames => _bundle == null ? [] : _bundle.file.BlockAndDirInfo.DirectoryInfos
        .Select(d => d.Name ?? string.Empty)
        .Where(n => !n.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) && !n.EndsWith(".resource", StringComparison.OrdinalIgnoreCase));

    private AssetsFileInstance? Entry(string name)
    {
        if (_bundle == null) return null;
        if (_entries.TryGetValue(name, out var known)) return known;
        int index = _bundle.file.BlockAndDirInfo.DirectoryInfos.FindIndex(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
        var loaded = index >= 0 ? _am.LoadAssetsFileFromBundle(_bundle, index, loadDeps: false) : null;
        return _entries[name] = loaded?.file != null ? loaded : null;
    }

    /// <summary>자켓을 꺼내 위아래를 바로 세우고, 짧은 변이 <paramref name="shortSide"/> 이하가 되게 줄인다. 없거나 읽지 못하면 null.</summary>
    /// <param name="asset"><see cref="JacketRef.Asset"/> 참고</param>
    public JacketPixels? Read(string asset, int shortSide = int.MaxValue)
    {
        var (file, info) = Find(asset);
        if (file == null || info == null) return null;
        bool typed = file.file.Metadata.TypeTreeEnabled;
        if ((AssetClassID)info.TypeId == AssetClassID.Sprite)
        {
            long id = typed ? _am.GetBaseField(file, info)["m_RD"]["texture"]["m_PathID"].AsLong : ReadSpriteTextureId(file.file, info);
            if (file.file.GetAssetInfo(id) is not { } target) return null;
            info = target;
        }
        if ((AssetClassID)info.TypeId != AssetClassID.Texture2D) return null;

        TextureFile? texture;
        byte[]? raw;
        if (typed)
        {
            texture = TextureFile.ReadTextureFile(_am.GetBaseField(file, info));
            if (!IsValidSize(texture.m_Width, texture.m_Height) || texture.m_StreamData.offset > long.MaxValue || texture.m_StreamData.size > MaxImageBytes) return null;
            raw = texture.FillPictureData(file);
        }
        else
        {
            (texture, raw) = ReadUntypedTexture(file.file, info);
        }
        if (texture == null || raw is not { Length: > 0 }) return null;

        byte[]? bgra = texture.DecodeTextureRaw(raw, useBgra: true);
        int w = texture.m_Width, h = texture.m_Height;
        return bgra == null || bgra.LongLength < (long)w * h * 4
            ? null
            : JacketPixels.Shrink(bgra, w, h, shortSide, bottomUp: true);
    }

    /// <summary>이름이 같은 TextAsset의 본문. 없으면 null. 형식 정보(TypeTree)가 없는 파일에서도 읽힌다.</summary>
    public byte[]? ReadText(string name)
    {
        var r = _main.file.Reader;
        foreach (var info in _main.file.GetAssetsOfType(AssetClassID.TextAsset))
        {
            r.Position = info.GetAbsoluteByteOffset(_main.file);
            if (ReadString(r) != name) continue;
            int length = r.ReadInt32();
            return length < 0 || length > info.ByteSize ? null : r.ReadBytes(length);
        }
        return null;
    }

    /// <summary>MonoBehaviour들의 바이트를 머리말(28바이트) 뒤부터, 곧 이름 문자열부터 넘긴다. <paramref name="entry"/>는 번들 안의 파일 이름이다.</summary>
    public IEnumerable<(long PathId, byte[] Data)> ReadBehaviours(string? entry = null, int maxBytes = 8 * 1024 * 1024)
    {
        var file = entry == null ? _main : Entry(entry);
        if (file == null) yield break;
        foreach (var info in file.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
        {
            if (info.ByteSize < 32 || info.ByteSize > maxBytes) continue;
            var r = file.file.Reader;
            r.Position = info.GetAbsoluteByteOffset(file.file) + 28;
            yield return (info.PathId, r.ReadBytes((int)info.ByteSize - 28));
        }
    }

    /// <summary>다른 오브젝트를 가리키는 값의 파일 번호(1부터)를 파일 이름으로 바꾼다. 모르는 번호면 null.</summary>
    public string? ReferencedFile(string? entry, int fileId)
    {
        var externals = (entry == null ? _main : Entry(entry))?.file.Metadata.Externals;
        return externals != null && fileId > 0 && fileId <= externals.Count ? Path.GetFileName(externals[fileId - 1].PathName) : null;
    }

    private static bool IsValidSize(int width, int height) =>
        width is > 0 and <= 16384 && height is > 0 and <= 16384 && (long)width * height * 4 <= MaxImageBytes;

    private (AssetsFileInstance? File, AssetFileInfo? Info) Find(string asset)
    {
        if (asset.Length == 0) return (_main, _main.file.GetAssetsOfType(AssetClassID.Texture2D).FirstOrDefault());

        int mark = asset.LastIndexOf('#');
        if (mark >= 0 && long.TryParse(asset.AsSpan(mark + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out long id))
        {
            var file = mark == 0 ? _main : Entry(asset[..mark]);
            return (file, file?.file.GetAssetInfo(id));
        }

        if (_byName == null)
        {
            _byName = new Dictionary<string, AssetFileInfo>(StringComparer.OrdinalIgnoreCase);
            var r = _main.file.Reader;
            foreach (var info in _main.file.GetAssetsOfType(AssetClassID.Texture2D))
            {
                r.Position = info.GetAbsoluteByteOffset(_main.file); // 이름이 맨 앞에 있어 전체를 풀지 않아도 된다.
                _byName.TryAdd(ReadString(r), info);
            }
        }
        return (_main, _byName.GetValueOrDefault(asset));
    }

    private static string ReadString(AssetsFileReader r)
    {
        int length = r.ReadInt32();
        if (length < 0 || length > 4096) throw new InvalidDataException($"문자열 길이가 이상합니다: {length}");
        string text = Encoding.UTF8.GetString(r.ReadBytes(length));
        r.Align();
        return text;
    }

    /// <summary>형식 정보(TypeTree)가 없는 Sprite에서 원본 텍스처의 PathId를 읽는다. 다른 파일의 텍스처면 0.</summary>
    private static long ReadSpriteTextureId(AssetsFile file, AssetFileInfo info)
    {
        var r = file.Reader;
        r.Position = info.GetAbsoluteByteOffset(file);
        ReadString(r);                         // m_Name
        r.Position += 16 + 8 + 16 + 4 + 8 + 4; // m_Rect, m_Offset, m_Border, m_PixelsToUnits, m_Pivot, m_Extrude
        r.ReadByte();                          // m_IsPolygon
        r.Align();
        r.Position += 16 + 8;                  // m_RenderDataKey
        int tags = r.ReadInt32();
        if (tags is < 0 or > 1024) return 0;
        for (int i = 0; i < tags; i++) ReadString(r);
        r.Position += 12;                      // m_SpriteAtlas
        return r.ReadInt32() == 0 ? r.ReadInt64() : 0; // m_RD.texture
    }

    /// <summary>
    /// 형식 정보(TypeTree)가 없는 Texture2D를 칸 순서대로 직접 읽는다(Unity 2022.2 이후). 그림은 같은 번들이나 옆의 .resS에 있을 수 있다.
    /// </summary>
    private (TextureFile? Texture, byte[]? Raw) ReadUntypedTexture(AssetsFile file, AssetFileInfo info)
    {
        var r = file.Reader;
        r.Position = info.GetAbsoluteByteOffset(file);
        ReadString(r);          // m_Name
        if (int.TryParse(file.Metadata.UnityVersion.Split('.')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int major) && major < 6000)
            r.ReadInt32();      // m_ForcedFallbackFormat (Unity 6에서 없어졌다)
        r.ReadInt32();          // m_DownscaleFallback, m_IsAlphaChannelOptional
        int width = r.ReadInt32(), height = r.ReadInt32();
        r.Position += 8;        // m_CompleteImageSize, m_MipsStripped
        int format = r.ReadInt32();
        r.Position += 8;        // m_MipCount, m_IsReadable·m_IsPreProcessed·m_IgnoreMipmapLimit
        ReadString(r);          // m_MipmapLimitGroupName
        r.Position += 8 + 8 + 24 + 8; // 스트리밍 밉맵, 이미지 수·차원, GLTextureSettings, 라이트맵·색 공간
        int blob = r.ReadInt32();
        if (!IsValidSize(width, height) || blob is < 0 or > 64 * 1024 * 1024) return (null, null);
        r.Position += blob;
        r.Align();

        byte[]? raw;
        int inline = r.ReadInt32();
        if (inline > 0)
        {
            if (inline > info.ByteSize) return (null, null);
            raw = r.ReadBytes(inline);
        }
        else
        {
            long offset = r.ReadInt64();
            long size = r.ReadUInt32();
            string name = Path.GetFileName(ReadString(r));
            if (name.Length == 0 || offset < 0 || size is <= 0 or > MaxImageBytes) return (null, null);
            raw = ReadStream(name, offset, (int)size);
        }
        return (new TextureFile { m_Width = width, m_Height = height, m_TextureFormat = format }, raw);
    }

    private byte[]? ReadStream(string name, long offset, int size)
    {
        if (_bundle != null)
        {
            var entry = _bundle.file.BlockAndDirInfo.DirectoryInfos
                .FirstOrDefault(d => string.Equals(Path.GetFileName(d.Name), name, StringComparison.OrdinalIgnoreCase));
            if (entry == null || entry.Offset < 0 || offset < 0 || offset > entry.DecompressedSize - size || entry.Offset > long.MaxValue - offset) return null;
            long pos = entry.Offset + offset;
            var reader = _bundle.file.DataReader;
            if (reader.BaseStream.CanSeek && size > reader.BaseStream.Length - pos) return null;
            reader.Position = pos;
            byte[] data = reader.ReadBytes(size);
            return data.Length == size ? data : null;
        }

        string path = Path.Combine(Path.GetDirectoryName(_path) ?? string.Empty, name);
        if (!File.Exists(path)) return null;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (offset > fs.Length - size) return null;
        fs.Position = offset;
        var raw = new byte[size];
        fs.ReadExactly(raw);
        return raw;
    }

    public void Dispose()
    {
        _am.UnloadAll(true);
        _stream.Dispose();
    }
}
