using System.Globalization;
using System.Text;
using UnbeatableBmsViewer.Models;

namespace UnbeatableBmsViewer.Services;

/// <summary>
/// UNBEATABLE 차트를 #BMSEDITER_PROFILE unbeatable 규격(.bms)으로 변환한다.
/// - 채널: 16(R-Top), 11(R-Mid), 12(R-Low), 13(L-Top), 14(L-Mid), 15(L-Low), 18(Flip)
/// </summary>
public static class BmsExporter
{
    private const int TicksPerMeasure = 192;

    public static string ToBms(ParsedChart chart, string? titleOverride = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("*---------------------- HEADER FIELD");
        sb.AppendLine("#PLAYER 1");
        sb.AppendLine($"#TITLE {titleOverride ?? chart.Title} [{chart.ChartName}]");
        if (!string.IsNullOrWhiteSpace(chart.Artist))
            sb.AppendLine($"#ARTIST {chart.Artist}");
        sb.AppendLine("#SUBTITLE UNBEATABLE");
        sb.AppendLine($"#BPM {chart.InitialBpm.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine("#BMSEDITER_PROFILE unbeatable");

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

        var bpmIds = new Dictionary<double, string>();
        int nextBpmIdx = 1;
        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            double rounded = Math.Round(ev.Bpm, 3);
            if (bpmIds.ContainsKey(rounded)) continue;
            string id = nextBpmIdx.ToString("X2");
            bpmIds[rounded] = id;
            sb.AppendLine($"#BPM{id} {rounded.ToString("0.###", CultureInfo.InvariantCulture)}");
            nextBpmIdx++;
            if (nextBpmIdx > 255) break;
        }

        sb.AppendLine();
        sb.AppendLine("*---------------------- MAIN DATA FIELD");

        var eventsByMeasure = new SortedDictionary<(int Measure, string Channel), string[]>();

        void PlaceEvent(double beat, string channel, string code)
        {
            if (beat < 0) beat = 0;
            int measure = (int)Math.Floor(beat);
            int tick = (int)Math.Round((beat - measure) * TicksPerMeasure);
            if (tick >= TicksPerMeasure)
            {
                measure++;
                tick -= TicksPerMeasure;
            }
            var key = (measure, channel);
            if (!eventsByMeasure.TryGetValue(key, out var arr))
            {
                arr = new string[TicksPerMeasure];
                Array.Fill(arr, "00");
                eventsByMeasure[key] = arr;
            }
            arr[tick] = code;
        }

        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            double rounded = Math.Round(ev.Bpm, 3);
            if (bpmIds.TryGetValue(rounded, out var id))
                PlaceEvent(ev.MeasureBeat, "08", id);
        }

        foreach (var note in chart.Notes)
        {
            if (note.HeightIndex == 3)
            {
                PlaceEvent(note.MeasureBeat, "18", note.NoteType == "Center" ? "0C" : "0B");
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
                PlaceEvent(note.MeasureBeat, ch, startCode);
                PlaceEvent(note.EndMeasureBeat, ch, endCode);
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
                PlaceEvent(note.MeasureBeat, ch, code);
            }
        }

        foreach (var ((measure, channel), arr) in eventsByMeasure)
        {
            int step = GcdAll(arr);
            sb.Append($"#{measure:D3}{channel}:");
            for (int i = 0; i < TicksPerMeasure; i += step)
                sb.Append(arr[i]);
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static int GcdAll(string[] arr)
    {
        int g = TicksPerMeasure;
        for (int i = 0; i < arr.Length; i++)
            if (arr[i] != "00") g = Gcd(g, i);
        return Math.Max(1, g);
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }
}
