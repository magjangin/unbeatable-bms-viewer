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
}

public sealed record ChartSlot(
    string Name,
    string Difficulty,
    string SourceFile,
    bool IsBundle,
    long PathId,
    string RawOsuText
);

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
