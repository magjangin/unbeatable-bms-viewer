using System.Buffers.Binary;
using System.Text;

namespace Hwa.Jackets;

/// <summary>
/// 형식 정보(TypeTree)가 없는 MonoBehaviour를 칸 순서대로 읽는다. 어긋난 길이를 만나면 <see cref="InvalidDataException"/>을 던져
/// 엉뚱한 값을 쓰지 않게 한다.
/// </summary>
public ref struct BehaviourReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _at;

    public readonly int Remaining => _data.Length - _at;

    public int Int()
    {
        int value = BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        return value;
    }

    /// <summary>배열 길이. 한 칸이 적어도 4바이트이므로 남은 자료보다 길 수 없다.</summary>
    public int Count()
    {
        int n = Int();
        return n >= 0 && n <= Remaining / 4 + 1 ? n : throw new InvalidDataException($"배열 길이가 이상합니다: {n}");
    }

    public string Text()
    {
        int length = Int();
        if (length < 0 || length > Remaining) throw new InvalidDataException($"문자열 길이가 이상합니다: {length}");
        string text = Encoding.UTF8.GetString(Take(length));
        _at = Math.Min((_at + 3) & ~3, _data.Length);
        return text;
    }

    /// <summary>다른 오브젝트를 가리키는 값. File이 0이면 같은 파일, 1부터는 참조 파일 목록의 순서다.</summary>
    public (int File, long PathId) Pointer() => (Int(), BinaryPrimitives.ReadInt64LittleEndian(Take(8)));

    public void Skip(int bytes) => Take(bytes);

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > Remaining) throw new InvalidDataException("자료가 중간에 끝났습니다.");
        var span = _data.Slice(_at, count);
        _at += count;
        return span;
    }
}
