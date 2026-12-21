using System.Globalization;
using UnbeatableBmsViewer.Models;

namespace UnbeatableBmsViewer.Parsers;

/// <summary>
/// UNBEATABLE 공식 비트맵(osu file format v14) 파서.
/// </summary>
public static class OsuBeatmapParser
{
    public sealed record OsuHeader(string Title, string Artist, string Version, string AudioFilename);

    public static OsuHeader ParseHeader(string raw, string fallbackName)
        => ParseHeaderFromLines(raw.Split('\n'), fallbackName);

    private static OsuHeader ParseHeaderFromLines(string[] lines, string fallbackName)
    {
        string title = fallbackName;
        bool hasTitleUnicode = false;
        string artist = "";
        string version = "Normal";
        string audio = "";

        string section = "";
        foreach (var rawLine in lines)
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line;
                if (section == "[HitObjects]") break;
                continue;
            }

            int colon = line.IndexOf(':');
            if (colon <= 0) continue;
            string key = line[..colon].Trim();
            string val = line[(colon + 1)..].Trim();

            if (section == "[General]" && key.Equals("AudioFilename", StringComparison.OrdinalIgnoreCase))
                audio = val;
            else if (section == "[Metadata]")
            {
                if (key.Equals("TitleUnicode", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(val))
                {
                    title = val;
                    hasTitleUnicode = true;
                }
                else if (key.Equals("Title", StringComparison.OrdinalIgnoreCase) && !hasTitleUnicode && !string.IsNullOrEmpty(val))
                    title = val;
                else if (key.Equals("ArtistUnicode", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(val))
                    artist = val;
                else if (key.Equals("Artist", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(artist))
                    artist = val;
                else if (key.Equals("Version", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(val))
                    version = val;
            }
        }
        return new OsuHeader(title, artist, version, audio);
    }

    public static ParsedChart Parse(string songId, string chartName, string raw)
    {
        var lines = raw.Split('\n');
        var header = ParseHeaderFromLines(lines, songId);
        var timingRaw = new List<(double TimeMs, double Bpm)>();
        var hitLines = new List<string>();

        string section = "";
        foreach (var rawLine in lines)
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line;
                continue;
            }

            if (section == "[TimingPoints]")
            {
                var p = line.Split(',');
                if (p.Length >= 2 &&
                    double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double tMs) &&
                    double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double beatLen) &&
                    double.IsFinite(tMs) && double.IsFinite(beatLen) && beatLen > 0)
                {
                    double bpm = 60000.0 / beatLen;
                    bool uninherited = p.Length < 7 || p[6].Trim() != "0";
                    if (uninherited && bpm > 0 && double.IsFinite(bpm))
                        timingRaw.Add((tMs, bpm));
                }
            }
            else if (section == "[HitObjects]")
            {
                hitLines.Add(line);
            }
        }

        // 동일 시각 타이밍 포인트의 파일 내 순서를 유지하도록 안정 정렬 사용
        timingRaw = timingRaw.OrderBy(t => t.TimeMs).ToList();
        var bpmEvents = new List<BpmEvent>();
        if (timingRaw.Count == 0)
        {
            bpmEvents.Add(new BpmEvent(0, 0, 120.0));
        }
        else
        {
            double cumBeat = 0.0;
            for (int i = 0; i < timingRaw.Count; i++)
            {
                var cur = timingRaw[i];
                if (i > 0)
                {
                    var prev = timingRaw[i - 1];
                    cumBeat += ((cur.TimeMs - prev.TimeMs) / 1000.0) * prev.Bpm / 240.0;
                }
                bpmEvents.Add(new BpmEvent(cur.TimeMs / 1000.0, cumBeat, cur.Bpm));
            }
        }

        double TimeSecToMeasureBeat(double sec)
        {
            BpmEvent active = bpmEvents[0];
            for (int i = 1; i < bpmEvents.Count; i++)
            {
                if (bpmEvents[i].TimeSec <= sec)
                    active = bpmEvents[i];
                else
                    break;
            }
            return active.MeasureBeat + (sec - active.TimeSec) * active.Bpm / 240.0;
        }

        // UNBEATABLE 엔진은 currentSide=0(Right)에서 시작해 lane 5(Flip)를 만날 때마다 토글한다
        int currentSide = 0;
        var notes = new List<ParsedNote>();

        foreach (var line in hitLines)
        {
            var p = line.Split(',');
            if (p.Length < 5) continue;
            if (!double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) || !double.IsFinite(x)) continue;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double timeMs) || !double.IsFinite(timeMs)) continue;
            if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int typeBits)) continue;
            if (!int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hitSound)) continue;

            double laneRaw = Math.Floor(x * 6.0 / 512.0) + 1.0;
            int lane = laneRaw < 1 ? 1 : laneRaw > 6 ? 6 : (int)laneRaw;
            double startSec = timeMs / 1000.0;
            double endSec = startSec;
            bool isHoldBit = (typeBits & 128) != 0;
            bool isBrawl = false;

            if (p.Length >= 6)
            {
                var extras = p[5].Split(':');
                if (isHoldBit && extras.Length >= 1 &&
                    double.TryParse(extras[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double endMs) &&
                    double.IsFinite(endMs) && endMs > timeMs)
                {
                    endSec = endMs / 1000.0;
                }
                int hsIdx = isHoldBit ? 1 : 0;
                if (extras.Length > hsIdx && extras[hsIdx].Trim() == "3")
                    isBrawl = true;
            }

            if (lane == 5)
            {
                // Flip / Center toggle
                bool isCenter = (hitSound & 2) != 0;
                if (!isCenter)
                    currentSide = 1 - currentSide;
                notes.Add(new ParsedNote(
                    startSec, startSec,
                    TimeSecToMeasureBeat(startSec), TimeSecToMeasureBeat(startSec),
                    currentSide, 3, isCenter ? "Center" : "Flip"));
                continue;
            }

            int heightIdx = lane switch
            {
                <= 3 => 0, // Top
                4 => 1,    // Low
                _ => 2     // Mid (6)
            };

            string noteType;
            if (isBrawl)
                noteType = "Brawl";
            else if (isHoldBit && endSec > startSec + 0.005)
            {
                noteType = (hitSound & 4) != 0 ? "Spam"
                    : (hitSound & 2) != 0 ? "Double"
                    : "Hold";
            }
            else
            {
                noteType = (hitSound & 4) != 0 ? "Setpiece"
                    : (hitSound & 2) != 0 ? "Dodge"
                    : "Default";
            }

            notes.Add(new ParsedNote(
                startSec,
                endSec,
                TimeSecToMeasureBeat(startSec),
                TimeSecToMeasureBeat(endSec),
                currentSide,
                heightIdx,
                noteType));
        }

        notes = notes.OrderBy(n => n.TimeSec).ToList();
        double durationSec = notes.Count > 0 ? notes.Max(n => Math.Max(n.TimeSec, n.EndTimeSec)) : 0.0;

        return new ParsedChart(
            songId,
            header.Title,
            header.Artist,
            chartName,
            bpmEvents[0].Bpm,
            durationSec,
            notes,
            bpmEvents,
            raw);
    }
}
