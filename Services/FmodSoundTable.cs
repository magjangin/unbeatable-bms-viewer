using System.Buffers.Binary;
using System.Text;

namespace UnbeatableBmsViewer.Services;

/// <summary>
/// FMOD <c>.bank</c>의 오디오 테이블(<c>STBL</c>). 게임은 곡 표의 이름(<c>Rhythm.BeatmapIndex.Song.name</c>)을
/// <c>getSoundInfo</c>에 넘겨 음원을 고르고, 표에는 그 이름의 해시와 샘플 번호만 있다. 샘플 이름은 65개가 똑같이
/// <c>audio</c>라서 이름만으로는 어느 곡인지 알 수 없다. 뱅크 전체(300MB)를 읽지 않고 필요한 샘플 하나만 꺼낸다.
/// </summary>
public sealed class FmodSoundTable
{
    private const int MaxTableBytes = 64 * 1024 * 1024;
    private const long MaxSampleBytes = 512L * 1024 * 1024;
    private const ulong DataOffsetMask = 0x0FFF_FFFFUL << 6;

    private readonly Stream _stream;
    private readonly Dictionary<ulong, int> _keys = [];
    private readonly byte[] _header;
    private readonly byte[] _sampleHeaders;
    private readonly List<(int Start, int Length, long DataOffset)> _samples = [];
    private readonly long _dataStart;
    private readonly long _dataSize;

    private FmodSoundTable(Stream stream, long fsbOffset, long fsbSize, Dictionary<ulong, int> keys)
    {
        _stream = stream;
        _keys = keys;
        byte[] head = Read(fsbOffset, 24);
        if (!UnbeatableScanner.TryReadFsb5Length(head, fsbSize, out _))
            throw new InvalidDataException("FSB5 머리글이 손상되었습니다.");
        _header = Read(fsbOffset, BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(4)) == 0 ? 64 : 60);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(8));
        uint sampleBytes = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(12));
        _sampleHeaders = Read(fsbOffset + _header.Length, sampleBytes);
        _dataStart = fsbOffset + _header.Length + sampleBytes + BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(16));
        _dataSize = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(20));

        int at = 0;
        for (uint i = 0; i < count; i++)
        {
            int start = at;
            ulong packed = BinaryPrimitives.ReadUInt64LittleEndian(Slice(at, 8));
            at += 8;
            for (bool more = (packed & 1) != 0; more;)
            {
                uint chunk = BinaryPrimitives.ReadUInt32LittleEndian(Slice(at, 4));
                more = (chunk & 1) != 0;
                int size = (int)(chunk >> 1 & 0x00FF_FFFF);
                Slice(at + 4, size);
                at += 4 + size;
            }
            _samples.Add((start, at - start, (long)((packed & DataOffsetMask) >> 6) * 16));
        }
    }

    /// <summary>오디오 테이블이 없는 뱅크면 null. 스트림은 이 객체를 쓰는 동안 열려 있어야 한다.</summary>
    public static FmodSoundTable? Open(Stream stream)
    {
        byte[]? banks = null, table = null;
        long end = stream.Length;
        for (long pos = 0; end - pos >= 12;)
        {
            byte[] head = Read(stream, pos, 12);
            string tag = Encoding.Latin1.GetString(head, 0, 4), kind = Encoding.Latin1.GetString(head, 8, 4);
            if (pos == 0 && (tag != "RIFF" || kind != "FEV ")) return null;
            long size = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(4));
            if (tag == "RIFF" || tag == "LIST" && kind == "PROJ")
            {
                pos += 12; // 안쪽 조각을 이어서 본다
                continue;
            }
            if (tag == "SNDH") banks = Read(stream, pos + 8, size);
            else if (tag == "STBL") table = Read(stream, pos + 8, size);
            if (banks != null && table != null) break;
            pos += 8 + size + (size & 1);
        }
        if (banks == null || table == null || table.Length < 12) return null;

        // STBL: u32 1, u32 음원 묶음 번호, u16 개수, u64 해시(오름차순), u16 개수, u24 샘플 번호
        uint bank = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(4));
        int count = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(8));
        int numbers = 10 + count * 8 + 2;
        long entry = 4 + bank * 8L; // SNDH: u16 표시, u16 칸 크기(8), 묶음마다 u32 위치, u32 크기
        if (count == 0 || numbers + count * 3 > table.Length || entry + 8 > banks.Length ||
            BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(numbers - 2)) != count)
            return null;

        var keys = new Dictionary<ulong, int>(count);
        for (int i = 0; i < count; i++)
        {
            int at = numbers + i * 3;
            keys[BinaryPrimitives.ReadUInt64LittleEndian(table.AsSpan(10 + i * 8))] = table[at] | table[at + 1] << 8 | table[at + 2] << 16;
        }
        long offset = BinaryPrimitives.ReadUInt32LittleEndian(banks.AsSpan((int)entry));
        return new FmodSoundTable(stream, offset, end - offset, keys);
    }

    /// <summary>그 곡 이름의 샘플 번호와 자료 크기. 표에 없으면 null.</summary>
    public (int Index, long Size)? Find(string key)
    {
        if (!_keys.TryGetValue(HashKey(key), out int index) || index >= _samples.Count) return null;
        long next = index + 1 < _samples.Count ? _samples[index + 1].DataOffset : _dataSize;
        long size = next - _samples[index].DataOffset;
        return size > 0 && next <= _dataSize ? (index, size) : null;
    }

    /// <summary>샘플 하나만 담은 FSB5</summary>
    public byte[] ReadSample(int index, long size)
    {
        var (start, length, dataOffset) = _samples[index];
        long total = _header.Length + length + size;
        if (size <= 0 || size > MaxSampleBytes || total > int.MaxValue ||
            dataOffset < 0 || _dataStart > _stream.Length - dataOffset || size > _stream.Length - (_dataStart + dataOffset))
            throw new InvalidDataException("FSB5 샘플 크기가 유효 범위를 벗어났습니다.");
        var fsb = new byte[total];
        _header.CopyTo(fsb, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(fsb.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(fsb.AsSpan(12), (uint)length);
        BinaryPrimitives.WriteUInt32LittleEndian(fsb.AsSpan(16), 0); // 이름 표 없음
        BinaryPrimitives.WriteUInt32LittleEndian(fsb.AsSpan(20), (uint)size);
        var sample = fsb.AsSpan(_header.Length, length);
        Slice(start, length).CopyTo(sample);
        BinaryPrimitives.WriteUInt64LittleEndian(sample, BinaryPrimitives.ReadUInt64LittleEndian(sample) & ~DataOffsetMask);
        _stream.Position = _dataStart + dataOffset;
        _stream.ReadExactly(fsb.AsSpan(_header.Length + length));
        return fsb;
    }

    /// <summary>FMOD가 표에 쓰는 해시(Bob Jenkins lookup3의 hashlittle2). 대소문자를 가린다.</summary>
    public static ulong HashKey(string key)
    {
        byte[] data = Encoding.UTF8.GetBytes(key);
        uint a = 0xDEADBEEF + (uint)data.Length, b = a, c = a;
        if (data.Length == 0) return (ulong)b << 32 | c;

        var rest = data.AsSpan();
        for (; rest.Length > 12; rest = rest[12..])
        {
            Add(rest);
            a -= c; a ^= uint.RotateLeft(c, 4); c += b;
            b -= a; b ^= uint.RotateLeft(a, 6); a += c;
            c -= b; c ^= uint.RotateLeft(b, 8); b += a;
            a -= c; a ^= uint.RotateLeft(c, 16); c += b;
            b -= a; b ^= uint.RotateLeft(a, 19); a += c;
            c -= b; c ^= uint.RotateLeft(b, 4); b += a;
        }
        Span<byte> last = stackalloc byte[12];
        last.Clear();
        rest.CopyTo(last);
        Add(last);
        c ^= b; c -= uint.RotateLeft(b, 14);
        a ^= c; a -= uint.RotateLeft(c, 11);
        b ^= a; b -= uint.RotateLeft(a, 25);
        c ^= b; c -= uint.RotateLeft(b, 16);
        a ^= c; a -= uint.RotateLeft(c, 4);
        b ^= a; b -= uint.RotateLeft(a, 14);
        c ^= b; c -= uint.RotateLeft(b, 24);
        return (ulong)b << 32 | c;

        void Add(ReadOnlySpan<byte> block)
        {
            a += BinaryPrimitives.ReadUInt32LittleEndian(block);
            b += BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);
            c += BinaryPrimitives.ReadUInt32LittleEndian(block[8..]);
        }
    }

    private ReadOnlySpan<byte> Slice(int start, int length) =>
        length <= _sampleHeaders.Length - start
            ? _sampleHeaders.AsSpan(start, length)
            : throw new InvalidDataException("FSB5 샘플 머리글이 잘렸습니다.");

    private byte[] Read(long position, long length) => Read(_stream, position, length);

    private static byte[] Read(Stream stream, long position, long length)
    {
        if (position < 0 || length < 0 || length > MaxTableBytes || position > stream.Length - length)
            throw new InvalidDataException("뱅크 파일이 잘렸습니다.");
        var data = new byte[length];
        stream.Position = position;
        stream.ReadExactly(data);
        return data;
    }
}
