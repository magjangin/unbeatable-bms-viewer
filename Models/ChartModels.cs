using Hwa.Jackets;

namespace UnbeatableBmsViewer.Models;

public sealed record SongEntry(
    string Id,
    string Title,
    string Artist,
    string AudioKey,
    IReadOnlyList<ChartSlot> Charts
)
{
    /// <summary>게임 곡 표에 있는 자켓과 그린 사람. 이야기에서만 나오는 곡처럼 자켓이 없는 곡도 있다.</summary>
    public JacketRef? Jacket { get; init; }
    public string? JacketArtist { get; init; }

    /// <summary>음원을 고르는 게임 안의 곡 이름. 한 제목에 여럿이면 채보가 많은 것부터.</summary>
    public IReadOnlyList<string> SoundKeys { get; } = Charts
        .Select(c => c.SoundKey).OfType<string>()
        .GroupBy(k => k).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
}

/// <param name="Note">같은 제목인데 다른 음원을 쓰는 채보가 있을 때의 안내</param>
public sealed record SongAudio(byte[] Bytes, string Ext, string? Note = null);

public sealed record ChartSlot(
    string Name,
    string Difficulty,
    string SourceFile,
    bool IsBundle,
    long PathId,
    string RawOsuText
)
{
    /// <summary>게임 곡 표의 이름(<c>Rhythm.BeatmapIndex.Song.name</c>). 표에 없는 비트맵이면 null.</summary>
    public string? SoundKey { get; init; }
}

public sealed record BpmEvent(
    double TimeSec,
    double MeasureBeat,
    double Bpm
);

public sealed record ParsedNote(
    double TimeSec,
    double EndTimeSec,
    double MeasureBeat,
    double EndMeasureBeat,
    int SideIndex,     // 0=Right, 1=Left
    int HeightIndex,   // 0=Top, 1=Low, 2=Mid, 3=Flip
    string NoteType    // Default, Dodge, Setpiece, Hold, Double, Spam, Brawl, Flip, Center
)
{
    public bool IsHold => EndTimeSec > TimeSec + 0.005;
}

public sealed record ParsedChart(
    string SongId,
    string Title,
    string Artist,
    string ChartName,
    double InitialBpm,
    double DurationSec,
    IReadOnlyList<ParsedNote> Notes,
    IReadOnlyList<BpmEvent> BpmEvents,
    string RawPreviewText
)
{
    public int TapCount => Notes.Count(n => !n.IsHold && n.HeightIndex != 3);
    public int HoldCount => Notes.Count(n => n.IsHold);
}
