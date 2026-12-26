using System.Globalization;
using System.Text;
using UnbeatableBmsViewer.Models;

namespace UnbeatableBmsViewer.Services;

/// <summary>
/// UNBEATABLE 차트를 #BMSEDITER_PROFILE unbeatable 규격(.bms)으로 변환한다.
/// - 채널: 16(R-Top), 11(R-Mid), 12(R-Low), 13(L-Top), 14(L-Mid), 15(L-Low), 18(Flip)
/// - #BMSEDITER_OFFSET: 0마디(첫 타이밍 포인트)가 오디오 시각 T0초에 놓이면 -T0*1000 ms를 기록한다
/// - 같은 채널·같은 칸 충돌은 덮어쓰지 않고 <see cref="BmsEventGrid"/>로 해소하거나 병합 수를 보고한다
/// </summary>
public static class BmsExporter
{
    private const int MaxBpmTableSize = 255;
    private const double EditorOffsetLimitMs = 60000.0;

    public static string ToBms(ParsedChart chart, string? titleOverride = null) =>
        Export(chart, titleOverride).Text;

    public static BmsExportResult Export(ParsedChart chart, string? titleOverride = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("*---------------------- HEADER FIELD");
        sb.AppendLine("#PLAYER 1");
        string safeTitle = (titleOverride ?? chart.Title).Replace('\r', ' ').Replace('\n', ' ');
        string safeChartName = chart.ChartName.Replace('\r', ' ').Replace('\n', ' ');
        sb.AppendLine($"#TITLE {safeTitle} [{safeChartName}]");
        if (!string.IsNullOrWhiteSpace(chart.Artist))
            sb.AppendLine($"#ARTIST {chart.Artist.Replace('\r', ' ').Replace('\n', ' ')}");
        sb.AppendLine("#SUBTITLE UNBEATABLE");
        double initialBpm = double.IsFinite(chart.InitialBpm) && Math.Round(chart.InitialBpm, 3) > 0 ? chart.InitialBpm : 120.0;
        sb.AppendLine($"#BPM {initialBpm.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine("#BMSEDITER_PROFILE unbeatable");

        var warnings = new List<string>();

        // BPM 변경 테이블 (#BPM01..): 출력 자릿수(0.###)와 같은 단위로 반올림해 부동소수 오차로 같은 BPM이 중복 등록되지 않게 한다
        var bpmIds = new Dictionary<double, string>();
        var emittedBpmChanges = new List<(double Beat, double Bpm)>();
        int droppedBpmChanges = 0;
        int invalidBpmChanges = 0;
        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            double key = Math.Round(ev.Bpm, 3);
            if (!double.IsFinite(key) || key <= 0)
            {
                invalidBpmChanges++;
                continue;
            }
            if (!bpmIds.ContainsKey(key))
            {
                if (bpmIds.Count >= MaxBpmTableSize)
                {
                    droppedBpmChanges++;
                    continue;
                }
                bpmIds[key] = (bpmIds.Count + 1).ToString("X2", CultureInfo.InvariantCulture);
            }
            // 같은 위치의 BPM 변경이 여러 개면 마지막 값만 유효
            if (emittedBpmChanges.Count > 0 && Math.Abs(emittedBpmChanges[^1].Beat - ev.MeasureBeat) < 1e-9)
                emittedBpmChanges[^1] = (ev.MeasureBeat, key);
            else
                emittedBpmChanges.Add((ev.MeasureBeat, key));
        }
        if (invalidBpmChanges > 0)
            warnings.Add($"유효하지 않은 BPM 변경 {invalidBpmChanges}개를 건너뛰었습니다");
        if (droppedBpmChanges > 0)
            warnings.Add($"BPM 종류가 {MaxBpmTableSize}개를 넘어 BPM 변경 {droppedBpmChanges}개를 출력하지 못했습니다");

        // 0마디보다 앞선 노트가 있으면 마디 단위로 뒤로 밀어 전부 담는다 (오프셋에 반영됨)
        double minBeat = 0.0;
        foreach (var n in chart.Notes)
            if (double.IsFinite(n.MeasureBeat) && n.MeasureBeat < minBeat)
                minBeat = n.MeasureBeat;
        foreach (var b in chart.BpmEvents)
            if (double.IsFinite(b.MeasureBeat) && b.MeasureBeat < minBeat)
                minBeat = b.MeasureBeat;
        double beatShift = minBeat < 0 ? Math.Ceiling(-minBeat) : 0.0;

        double? offsetMs = ComputeEditorOffsetMs(chart, emittedBpmChanges, beatShift);
        if (offsetMs is { } off && double.IsFinite(off))
        {
            if (Math.Abs(off) > EditorOffsetLimitMs)
            {
                warnings.Add($"오디오 오프셋 {off.ToString("0.#", CultureInfo.InvariantCulture)}ms가 에디터 한계(±60000ms)를 넘어 잘렸습니다");
                off = Math.Clamp(off, -EditorOffsetLimitMs, EditorOffsetLimitMs);
            }
            string offText = off.ToString("0.####", CultureInfo.InvariantCulture);
            if (Math.Abs(off) >= 0.0001 && offText != "0" && offText != "-0")
                sb.AppendLine($"#BMSEDITER_OFFSET {offText}");
        }

        sb.AppendLine("#WAV01 Default.wav");
        sb.AppendLine("#WAV02 Dodge.wav");
        sb.AppendLine("#WAV03 Setpiece.wav");
        sb.AppendLine("#WAV04 Hold.wav");
        sb.AppendLine("#WAV05 Hold_end.wav");
        sb.AppendLine("#WAV06 Double.wav");
        sb.AppendLine("#WAV07 Double_end.wav");
        sb.AppendLine("#WAV08 Spam.wav");
        sb.AppendLine("#WAV09 Spam_end.wav");
        sb.AppendLine("#WAV0A Brawl.wav");
        sb.AppendLine("#WAV0B Flip.wav");
        sb.AppendLine("#WAV0C Center.wav");

        foreach (var (bpm, id) in bpmIds.OrderBy(kv => kv.Value, StringComparer.Ordinal))
            sb.AppendLine($"#BPM{id} {bpm.ToString("0.###", CultureInfo.InvariantCulture)}");

        sb.AppendLine();
        sb.AppendLine("*---------------------- MAIN DATA FIELD");

        var grid = new BmsEventGrid();

        foreach (var (beat, bpm) in emittedBpmChanges)
            grid.PlaceTap(beat + beatShift, "08", bpmIds[bpm]);
        int bpmCollisions = grid.MergedCount;

        foreach (var note in chart.Notes)
        {
            if (note.HeightIndex == 3)
            {
                grid.PlaceTap(note.MeasureBeat + beatShift, "18", note.NoteType == "Center" ? "0C" : "0B");
                continue;
            }

            string ch = (note.SideIndex, note.HeightIndex) switch
            {
                (0, 0) => "16", // Right Top
                (0, 2) => "11", // Right Mid
                (0, 1) => "12", // Right Low
                (1, 0) => "13", // Left Top
                (1, 2) => "14", // Left Mid
                _ => "15"       // Left Low
            };

            if (note.IsHold)
            {
                (string startCode, string endCode) = note.NoteType switch
                {
                    "Double" => ("06", "07"),
                    "Spam" => ("08", "09"),
                    _ => ("04", "05")
                };
                grid.PlaceHold(note.MeasureBeat + beatShift, note.EndMeasureBeat + beatShift, ch, startCode, endCode);
            }
            else
            {
                string code = note.NoteType switch
                {
                    "Dodge" => "02",
                    "Setpiece" => "03",
                    "Brawl" => "0A",
                    _ => "01"
                };
                grid.PlaceTap(note.MeasureBeat + beatShift, ch, code);
            }
        }

        grid.AppendLines(sb);

        int mergedNotes = grid.MergedCount - bpmCollisions;
        if (bpmCollisions > 0)
            warnings.Add($"같은 위치의 BPM 변경 {bpmCollisions}개를 출력하지 못했습니다");

        return new BmsExportResult(sb.ToString(), mergedNotes, offsetMs ?? 0.0, warnings);
    }

    /// <summary>
    /// 출력한 #BPM / 마디 계산으로 구한 차트 시각과 파서가 계산한 오디오 시각(TimeSec)의 차이(ms).
    /// bms editer 규칙: 차트 시각 = 오디오 시각 + offset/1000.
    /// 기준점은 첫 BPM 이벤트(없으면 첫 노트)이며, 파서 모델이 일관되면 모든 노트에서 같은 값이 된다.
    /// </summary>
    public static double? ComputeEditorOffsetMs(ParsedChart chart, IReadOnlyList<(double Beat, double Bpm)> emittedBpmChanges, double beatShift)
    {
        double anchorBeat, anchorTimeSec;
        if (chart.BpmEvents.Count > 0)
        {
            anchorBeat = chart.BpmEvents[0].MeasureBeat;
            anchorTimeSec = chart.BpmEvents[0].TimeSec;
        }
        else if (chart.Notes.Count > 0)
        {
            anchorBeat = chart.Notes[0].MeasureBeat;
            anchorTimeSec = chart.Notes[0].TimeSec;
        }
        else
        {
            return null;
        }

        if (!double.IsFinite(anchorBeat) || !double.IsFinite(anchorTimeSec))
            return null;

        double roundedInitial = Math.Round(chart.InitialBpm, 3);
        double initialBpm = double.IsFinite(roundedInitial) && roundedInitial > 0 ? roundedInitial : 120.0;
        double chartSec = ChartSecondsAt(initialBpm, emittedBpmChanges, anchorBeat + beatShift, beatShift);
        return (chartSec - anchorTimeSec) * 1000.0;
    }

    /// <summary>#BPM과 마디(1.0 = 4/4 한 마디) 위치에 놓인 BPM 변경만으로 계산한 차트 시각(초).</summary>
    public static double ChartSecondsAt(double initialBpm, IReadOnlyList<(double Beat, double Bpm)> bpmChanges, double beat, double beatShift = 0.0)
    {
        if (!double.IsFinite(beat)) return 0.0;
        double sec = 0.0;
        double curBeat = 0.0;
        double bpm = double.IsFinite(initialBpm) && initialBpm > 0 ? initialBpm : 120.0;
        foreach (var (changeBeat, changeBpm) in bpmChanges.OrderBy(c => c.Beat))
        {
            if (!double.IsFinite(changeBeat)) continue;
            double b = Math.Max(0, changeBeat + beatShift);
            if (b >= beat) break;
            sec += (b - curBeat) * 240.0 / bpm;
            curBeat = b;
            if (double.IsFinite(changeBpm) && changeBpm > 0) bpm = changeBpm;
        }
        return sec + (beat - curBeat) * 240.0 / bpm;
    }
}

/// <summary>
/// BMS 출력 결과. <see cref="MergedNotes"/>는 같은 칸에 겹쳐 합쳐진 노트 수,
/// <see cref="Warnings"/>는 그 밖의 경고(BPM 테이블 초과 등).
/// </summary>
public sealed record BmsExportResult(
    string Text,
    int MergedNotes,
    double OffsetMs,
    IReadOnlyList<string> Warnings
)
{
    public string WarningText => FormatWarnings(MergedNotes, Warnings);

    public static string FormatWarnings(int mergedNotes, IEnumerable<string> warnings)
    {
        var parts = new List<string>();
        if (mergedNotes > 0)
            parts.Add($"{mergedNotes}개 노트가 겹쳐 합쳐졌습니다");
        parts.AddRange(warnings.Distinct());
        return string.Join(" / ", parts);
    }
}
