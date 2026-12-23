namespace Hwa.Jackets;

/// <summary>
/// 곡 목록 자켓 한 장의 위치. <see cref="File"/>은 번들(.bundle, 확장자 없는 번들)이나 .assets 파일이고
/// <see cref="Asset"/>은 텍스처 이름, <c>#PathId</c>(Texture2D·Sprite), <c>번들 안 파일#PathId</c>, 빈 문자열(첫 텍스처) 중 하나다.
/// </summary>
public sealed record JacketRef(string File, string Asset);

/// <summary>
/// 읽을 자켓의 차례를 정한다. 방금 화면에 들어온 줄이 먼저고, 한 파일은 한 작업자만 연다
/// (게임에 따라 자켓이 모두 한 번들에 들어 있어서, 여럿이 열면 같은 파일을 여러 번 풀게 된다).
/// </summary>
public sealed class JacketQueue(int maxPending)
{
    private readonly object _gate = new();
    private readonly List<JacketRef> _pending = [];
    private readonly HashSet<string> _held = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>맨 앞 차례로 넣는다. 쌓인 것이 많으면 오래된 것부터 버린다(다시 보이면 다시 요청된다).</summary>
    public void Push(JacketRef key)
    {
        lock (_gate)
        {
            _pending.Remove(key);
            _pending.Add(key);
            if (_pending.Count > maxPending) _pending.RemoveAt(0);
        }
    }

    public void Clear()
    {
        lock (_gate) _pending.Clear();
    }

    /// <summary>
    /// 다음에 읽을 것을 꺼낸다. <paramref name="held"/>는 이 작업자가 지금 열어 둔 파일이고, 꺼낸 파일로 바뀐다.
    /// 할 일이 없으면 열어 둔 파일을 내려놓고 false를 돌려준다.
    /// </summary>
    public bool TryTake(ref string? held, out JacketRef key)
    {
        lock (_gate)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var candidate = _pending[i];
                bool mine = string.Equals(candidate.File, held, StringComparison.OrdinalIgnoreCase);
                if (!mine && _held.Contains(candidate.File)) continue;
                _pending.RemoveAt(i);
                if (!mine)
                {
                    if (held != null) _held.Remove(held);
                    _held.Add(candidate.File);
                    held = candidate.File;
                }
                key = candidate;
                return true;
            }
            if (held != null) _held.Remove(held);
            held = null;
            key = null!;
            return false;
        }
    }
}
