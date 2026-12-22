using System.Text;

namespace UnbeatableBmsViewer.Services;

/// <summary>
/// 마디/채널별 BMS 이벤트 배치 그리드.
/// - 기본은 한 마디 192분할에 반올림 배치 (기존 출력과 동일)
/// - 같은 칸이 이미 차 있으면 절대 덮어쓰지 않는다:
///   1) 홀드 끝 뒤에 오는 시작/단노트는 1/768마디 뒤로, 시작 앞에 오는 홀드 끝은 1/768마디 앞으로 한 칸 이동
///   2) 실제 시각이 다른데 192분할 반올림으로 겹친 경우 768분할 원래 위치(또는 ±1칸)에 배치
///   3) 같은 시각의 동시 노트도 버리지 않고 1/768마디 옆 빈 칸에 둔다(끝은 앞, 나머지는 뒤부터. 단노트는 3칸 옆까지 본다)
///   4) 그래도 안 되면 프로필에 예비 채널이 있을 때만 예비 채널 사용
///   5) 모두 실패하면 병합(누락) 이벤트로 집계 → <see cref="MergedCount"/>
/// </summary>
public sealed class BmsEventGrid
{
    public const int BaseTicks = 192;
    public const int FineTicks = 768;
    public const int MaxMeasure = 999_999;
    private const int FinePerBase = FineTicks / BaseTicks;
    private const double SameTimeEpsilon = 1e-9;

    private readonly record struct Slot(string Code, bool IsEnd, double Beat);

    private readonly Dictionary<(string Channel, long Pos), Slot> _slots = new();

    /// <summary>겹쳐서 배치하지 못하고 합쳐진(버려진) 노트 수. 홀드는 1개로 센다.</summary>
    public int MergedCount { get; private set; }

    /// <summary>단노트/BPM 등 단일 이벤트 배치. 실패 시 MergedCount 증가 후 false.</summary>
    public bool PlaceTap(double beat, string channel, string code, string? spareChannel = null)
    {
        foreach (var ch in Candidates(channel, spareChannel))
        {
            long pos = Resolve(ch, beat, isEnd: false, minPos: long.MinValue, isTap: true);
            if (pos < 0) continue;
            _slots[(ch, pos)] = new Slot(code, false, beat);
            return true;
        }
        MergedCount++;
        return false;
    }

    /// <summary>
    /// 홀드 시작/끝 쌍 배치. 시작과 끝은 항상 같은 채널에 놓이며(채널을 홀드 단위로 한 번만 고름),
    /// 끝은 반드시 시작보다 뒤 칸에 놓인다. 실패 시 MergedCount 증가 후 false.
    /// </summary>
    public bool PlaceHold(double startBeat, double endBeat, string channel, string startCode, string endCode, string? spareChannel = null)
    {
        foreach (var ch in Candidates(channel, spareChannel))
        {
            long sp = Resolve(ch, startBeat, isEnd: false, minPos: long.MinValue);
            if (sp < 0) continue;
            long ep = Resolve(ch, endBeat, isEnd: true, minPos: sp + 1);
            if (ep < 0) continue;
            _slots[(ch, sp)] = new Slot(startCode, false, startBeat);
            _slots[(ch, ep)] = new Slot(endCode, true, endBeat);
            return true;
        }
        MergedCount++;
        return false;
    }

    /// <summary>#mmmcc:... 데이터 줄을 마디→채널 순으로 출력한다.</summary>
    public void AppendLines(StringBuilder sb)
    {
        var lines = new SortedDictionary<(int Measure, string Channel), string[]>();
        foreach (var ((channel, pos), slot) in _slots)
        {
            int measure = (int)(pos / FineTicks);
            int tick = (int)(pos % FineTicks);
            var key = (measure, channel);
            if (!lines.TryGetValue(key, out var arr))
            {
                arr = new string[FineTicks];
                Array.Fill(arr, "00");
                lines[key] = arr;
            }
            arr[tick] = slot.Code;
        }

        foreach (var ((measure, channel), arr) in lines)
        {
            int step = GcdAll(arr);
            sb.Append($"#{measure:D3}{channel}:");
            for (int i = 0; i < FineTicks; i += step)
                sb.Append(arr[i]);
            sb.AppendLine();
        }
    }

    private static IEnumerable<string> Candidates(string channel, string? spareChannel)
    {
        yield return channel;
        if (!string.IsNullOrEmpty(spareChannel) && spareChannel != channel)
            yield return spareChannel;
    }

    /// <summary>기존 출력과 같은 192분할 반올림 위치(768분할 절대 칸 번호). 비유한/범위 초과 값은 -1.</summary>
    private static long BasePos(double beat)
    {
        if (!double.IsFinite(beat) || beat > MaxMeasure) return -1;
        if (beat < 0) beat = 0;
        long measure = (long)Math.Floor(beat);
        long tick = (long)Math.Round((beat - measure) * BaseTicks);
        return measure * FineTicks + tick * FinePerBase;
    }

    private static double ExactFine(double beat) => Math.Max(0, beat) * FineTicks;

    /// <summary>배치 가능한 칸을 찾는다(상태 변경 없음). 없으면 -1.</summary>
    private long Resolve(string channel, double beat, bool isEnd, long minPos, bool isTap = false)
    {
        long g = BasePos(beat);
        if (g < 0) return -1;
        if (g < minPos)
        {
            // 192분할로는 시작과 같은 칸이 되는 아주 짧은 홀드: 시작 바로 다음 1/768 칸
            return minPos - g <= FinePerBase && IsFree(channel, minPos) ? minPos : -1;
        }
        if (!_slots.TryGetValue((channel, g), out var existing))
            return g;

        long alt;
        if (existing.IsEnd && !isEnd)
        {
            alt = g + 1; // 홀드 끝이 우선, 뒤따르는 시작/단노트를 한 칸 뒤로
        }
        else if (!existing.IsEnd && isEnd)
        {
            alt = g - 1; // 끝은 시작보다 앞 칸
        }
        else if (Math.Abs(existing.Beat - beat) > SameTimeEpsilon)
        {
            // 서로 다른 시각이 192분할 반올림으로 겹침 → 768분할 원래 위치
            alt = (long)Math.Round(ExactFine(beat));
            if (alt == g)
                alt = beat > existing.Beat ? g + 1 : g - 1;
        }
        else
        {
            // 같은 채널, 같은 시각의 동시 노트: 게임 채보에 실제로 있으므로(단노트+홀드 등) 버리지 않는다
            alt = isEnd ? g - 1 : g + 1;
        }

        if (CanUse(channel, alt, minPos)) return alt;

        // 옆 칸도 차 있으면 반대쪽까지만 본다. 홀드 시작은 앞으로 당기지 않는다.
        if (isEnd) return CanUse(channel, g + 1, minPos) ? g + 1 : -1;
        if (CanUse(channel, g + 1, minPos)) return g + 1;
        if (!isTap) return -1;
        if (CanUse(channel, g - 1, minPos)) return g - 1;
        // 단노트는 한 순간에 같은 채널로 최대 5개까지 겹치므로 3칸 옆까지 본다
        for (int d = 2; d <= 3; d++)
        {
            if (CanUse(channel, g + d, minPos)) return g + d;
            if (CanUse(channel, g - d, minPos)) return g - d;
        }
        return -1;
    }

    private bool CanUse(string channel, long pos, long minPos) =>
        pos >= 0 && pos >= minPos && IsFree(channel, pos);

    private bool IsFree(string channel, long pos) => !_slots.ContainsKey((channel, pos));

    private static int GcdAll(string[] arr)
    {
        int g = FineTicks;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != "00")
                g = Gcd(g, i);
        }
        return Math.Max(1, g);
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }
}
