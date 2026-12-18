using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Fmod5Sharp;
using UnbeatableBmsViewer.Models;
using UnbeatableBmsViewer.Parsers;

namespace UnbeatableBmsViewer.Services;

public static class UnbeatableScanner
{
    public const string DefaultGamePath = @"H:\steam\steamapps\common\UNBEATABLE";

    public static IReadOnlyList<SongEntry> ScanSongs(string gameRoot) => ScanSongs(gameRoot, failures: null);

    /// <summary>
    /// 곡 목록을 스캔한다. 읽지 못한 번들/에셋 파일은 건너뛰고, <paramref name="failures"/>가 있으면
    /// "파일 이름: 원인" 형식으로 모아 화면에 알릴 수 있게 한다.
    /// </summary>
    public static IReadOnlyList<SongEntry> ScanSongs(string gameRoot, ICollection<string>? failures)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
            return [];

        string dataDir = Path.Combine(gameRoot, "UNBEATABLE_Data");
        if (!Directory.Exists(dataDir)) return [];

        var allCharts = new List<(OsuBeatmapParser.OsuHeader Header, ChartSlot Slot)>();

        // 1. resources.assets (공식 본편 비트맵)
        string resAssets = Path.Combine(dataDir, "resources.assets");
        if (File.Exists(resAssets))
            ScanAssetsFile(resAssets, isBundle: false, allCharts, failures);

        // 2. StreamingAssets/DLC/*.dlc (DLC Unity AssetBundle)
        string dlcDir = Path.Combine(dataDir, "StreamingAssets", "DLC");
        if (Directory.Exists(dlcDir))
        {
            foreach (var dlc in Directory.GetFiles(dlcDir, "*.dlc"))
                ScanAssetsFile(dlc, isBundle: true, allCharts, failures);
        }

        // 곡별로 그룹핑 (Title + AudioFilename 기준)
        var songs = allCharts
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Header.Title) ? x.Slot.Name : x.Header.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var first = g.First().Header;
                var slots = g.Select(x => x.Slot)
                    .OrderBy(s => DifficultyOrder(s.Difficulty))
                    .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                string id = SanitizeId(first.Title);
                return new SongEntry(id, first.Title, first.Artist, first.AudioFilename, slots);
            })
            .OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return songs;
    }

    private static void ScanAssetsFile(
        string filePath,
        bool isBundle,
        List<(OsuBeatmapParser.OsuHeader Header, ChartSlot Slot)> output,
        ICollection<string>? failures)
    {
        var am = new AssetsManager();
        try
        {
            AssetsFileInstance afile;
            if (isBundle)
            {
                var bun = am.LoadBundleFile(filePath, unpackIfPacked: false);
                afile = am.LoadAssetsFileFromBundle(bun, 0, loadDeps: false);
            }
            else
            {
                afile = am.LoadAssetsFile(filePath, loadDeps: false);
            }

            foreach (var info in afile.file.GetAssetsOfType(AssetClassID.TextAsset))
            {
                string? name = null;
                byte[]? bytes = null;
                try
                {
                    var bf = am.GetBaseField(afile, info);
                    if (bf != null)
                    {
                        name = bf["m_Name"].AsString;
                        bytes = bf["m_Script"].AsByteArray;
                    }
                }
                catch
                {
                    // TypeTree 없는 Unity 6 .assets 파일은 직접 TextAsset 바이너리 레이아웃 읽기
                }

                if (bytes == null)
                {
                    if (!TryReadTextAssetDirect(afile.file, info, out name, out bytes))
                        continue;
                }

                if (bytes == null || bytes.Length < 40) continue;

                string head = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 256));
                if (!head.Contains("osu file format", StringComparison.OrdinalIgnoreCase) &&
                    !head.Contains("[HitObjects]", StringComparison.OrdinalIgnoreCase))
                    continue;

                string fullText = Encoding.UTF8.GetString(bytes);
                var header = OsuBeatmapParser.ParseHeader(fullText, name ?? $"chart_{info.PathId}");
                output.Add((header, new ChartSlot(name ?? header.Title, header.Version, filePath, isBundle, info.PathId, fullText)));
            }
        }
        catch (Exception ex)
        {
            // 비호환 번들은 건너뛰되, 창 앱에서는 콘솔 출력이 보이지 않으므로 호출한 쪽(상태 표시줄)에 넘긴다.
            failures?.Add($"{Path.GetFileName(filePath)}: {ex.Message}");
        }
        finally
        {
            am.UnloadAll(true);
        }
    }

    private static bool TryReadTextAssetDirect(AssetsFile file, AssetFileInfo info, out string? name, out byte[]? bytes)
    {
        name = null;
        bytes = null;
        try
        {
            return TryReadTextAssetPayload(file.Reader, info.GetAbsoluteByteOffset(file), info.ByteSize, out name, out bytes);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>TextAsset 본문(이름 길이·이름·정렬·스크립트 길이·스크립트)의 최대 크기.</summary>
    public const int MaxTextAssetScriptBytes = 32 * 1024 * 1024;

    /// <summary>
    /// TypeTree 없는 TextAsset 바이너리를 직접 읽는다. 모든 길이는 에셋 범위(<paramref name="assetStart"/>부터
    /// <paramref name="byteSize"/>, 0 이하이거나 스트림 밖이면 스트림 끝까지) 안에 있어야 하며,
    /// 음수·초과 길이는 메모리를 잡기 전에 거부한다.
    /// </summary>
    public static bool TryReadTextAssetPayload(AssetsFileReader reader, long assetStart, long byteSize, out string? name, out byte[]? bytes)
    {
        name = null;
        bytes = null;

        long streamLen = reader.BaseStream.Length;
        if (assetStart < 0 || assetStart > streamLen) return false;
        long assetEnd = byteSize > 0 && byteSize <= streamLen - assetStart
            ? assetStart + byteSize
            : streamLen;

        reader.Position = assetStart;
        if (assetEnd - reader.Position < 4) return false;
        int nameLen = reader.ReadInt32();
        if (nameLen < 0 || nameLen > 4096 || nameLen > assetEnd - reader.Position) return false;
        byte[] nameBytes = reader.ReadBytes(nameLen);
        if (nameBytes.Length != nameLen) return false;

        reader.Align();
        if (assetEnd - reader.Position < 4) return false;
        int scriptLen = reader.ReadInt32();
        if (scriptLen < 0 || scriptLen > MaxTextAssetScriptBytes || scriptLen > assetEnd - reader.Position) return false;
        byte[] scriptBytes = reader.ReadBytes(scriptLen);
        if (scriptBytes.Length != scriptLen) return false;

        name = Encoding.UTF8.GetString(nameBytes);
        bytes = scriptBytes;
        return true;
    }

    /// <summary>스캔 결과 문구. 읽지 못한 파일이 있으면 개수와 첫 번째 원인을 덧붙인다.</summary>
    public static string FormatScanSummary(int songCount, IReadOnlyList<string> failures) => failures.Count switch
    {
        0 => $"{songCount}곡 발견",
        1 => $"{songCount}곡 발견 — 읽지 못한 파일 1개: {failures[0]}",
        _ => $"{songCount}곡 발견 — 읽지 못한 파일 {failures.Count}개 (첫 번째: {failures[0]})",
    };

    public static ParsedChart LoadChart(SongEntry song, ChartSlot slot)
        => OsuBeatmapParser.Parse(song.Id, slot.Difficulty, slot.RawOsuText);

    public static (byte[] Bytes, string Ext)? ExtractAudioBytes(string gameRoot, SongEntry song)
    {
        if (string.IsNullOrWhiteSpace(gameRoot)) return null;
        string saDir = Path.Combine(gameRoot, "UNBEATABLE_Data", "StreamingAssets");
        if (!Directory.Exists(saDir)) return null;

        string targetStem = Path.GetFileNameWithoutExtension(song.AudioKey ?? "").Trim();
        string titleNorm = NormalizeKey(song.Title);
        string stemNorm = NormalizeKey(targetStem);

        foreach (var bankName in new[] { "BGM.bank", "Master.bank" })
        {
            string bankPath = Path.Combine(saDir, bankName);
            if (!File.Exists(bankPath)) continue;

            try
            {
                byte[] bankBytes = File.ReadAllBytes(bankPath);
                int searchPos = 0;
                while (searchPos < bankBytes.Length)
                {
                    int fsbIdx = bankBytes.AsSpan(searchPos).IndexOf("FSB5"u8);
                    if (fsbIdx < 0) break;
                    int absIdx = searchPos + fsbIdx;
                    searchPos = absIdx + 4;

                    if (!FsbLoader.TryLoadFsbFromByteArray(bankBytes[absIdx..], out var bank) || bank == null)
                        continue;

                    foreach (var sample in bank.Samples)
                    {
                        string sName = NormalizeKey(sample.Name ?? "");
                        if (string.IsNullOrEmpty(sName)) continue;

                        if ((!string.IsNullOrEmpty(stemNorm) && sName.Contains(stemNorm, StringComparison.OrdinalIgnoreCase)) ||
                            (!string.IsNullOrEmpty(titleNorm) && titleNorm.Length >= 3 && sName.Contains(titleNorm, StringComparison.OrdinalIgnoreCase)))
                        {
                            if (sample.RebuildAsStandardFileFormat(out byte[]? audio, out string? ext) &&
                                audio != null && !string.IsNullOrEmpty(ext))
                            {
                                return (audio, ext);
                            }
                        }
                    }
                }
            }
            catch
            {
                // 다음 뱅크 시도
            }
        }
        return null;
    }

    private static string NormalizeKey(string s)
        => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static string SanitizeId(string title)
        => FileNameSanitizer.Sanitize(title, "untitled");

    private static int DifficultyOrder(string diff) => diff.ToLowerInvariant() switch
    {
        "beginner" => 0,
        "easy" => 1,
        "normal" => 2,
        "hard" => 3,
        "unbeatable" => 4,
        "star" => 5,
        _ => 10
    };

    public static void RunVerifyCli(string gameRoot, string query)
    {
        var songs = ScanSongs(gameRoot);
        Console.WriteLine($"Total songs: {songs.Count} (total charts: {songs.Sum(s => s.Charts.Count)})");
        var song = string.IsNullOrWhiteSpace(query)
            ? songs.FirstOrDefault()
            : songs.FirstOrDefault(s => s.Title.Contains(query, StringComparison.OrdinalIgnoreCase));
        if (song == null)
        {
            Console.WriteLine("No songs found.");
            return;
        }

        Console.WriteLine($"Verifying: {song.Title} - {song.Artist} (AudioKey='{song.AudioKey}', {song.Charts.Count} charts)");
        foreach (var slot in song.Charts.Take(4))
        {
            var chart = LoadChart(song, slot);
            string bms = BmsExporter.ToBms(chart, song.Title);
            Console.WriteLine($"  Chart [{slot.Difficulty}] {slot.Name}: BPM={chart.InitialBpm:0.##}, Notes={chart.Notes.Count} (Tap={chart.TapCount}, Hold={chart.HoldCount}), BMS={bms.Split('\n').Length} lines");
        }
    }
}
