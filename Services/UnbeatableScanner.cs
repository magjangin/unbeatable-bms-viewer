using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Fmod5Sharp;
using Fmod5Sharp.FmodTypes;
using Hwa.Jackets;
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
        var covers = new Dictionary<(string File, long PathId), SongCover>();
        var soundKeys = new Dictionary<(string File, long PathId), string>();

        // 1. resources.assets (공식 본편 비트맵)
        string resAssets = Path.Combine(dataDir, "resources.assets");
        if (File.Exists(resAssets))
        {
            ScanAssetsFile(resAssets, isBundle: false, allCharts, failures);
            UnbeatableCovers.Collect(resAssets, covers, soundKeys);
        }

        // 2. StreamingAssets/DLC/*.dlc (DLC Unity AssetBundle)
        string dlcDir = Path.Combine(dataDir, "StreamingAssets", "DLC");
        if (Directory.Exists(dlcDir))
        {
            foreach (var dlc in Directory.GetFiles(dlcDir, "*.dlc"))
            {
                ScanAssetsFile(dlc, isBundle: true, allCharts, failures);
                UnbeatableCovers.Collect(dlc, covers, soundKeys);
            }
        }

        // 곡별로 그룹핑 (Title 기준, 비어 있으면 에셋 이름)
        var songs = allCharts
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Header.Title) ? x.Slot.Name : x.Header.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var first = g.First().Header;
                string title = string.IsNullOrWhiteSpace(first.Title) ? g.Key : first.Title;
                var slots = g.Select(x => x.Slot with { SoundKey = soundKeys.GetValueOrDefault((x.Slot.SourceFile, x.Slot.PathId)) })
                    .OrderBy(s => DifficultyOrder(s.Difficulty))
                    .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                string id = SanitizeId(title);
                var cover = slots.Select(s => covers.GetValueOrDefault((s.SourceFile, s.PathId))).FirstOrDefault(c => c != null);
                return new SongEntry(id, title, first.Artist, first.AudioFilename, slots)
                {
                    Jacket = cover?.Jacket,
                    JacketArtist = cover?.Artist,
                };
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
            // AssetsTools.NET 3.0.2의 LoadBundleFile(path)/LoadAssetsFile(path)는 실패 시 내부 FileStream을 닫지 않아
            // Windows에서 파일 핸들이 누수되므로, 호출 측에서 스트림 수명을 직접 관리한다.
            using var fs = File.OpenRead(filePath);
            AssetsFileInstance? afile;
            if (isBundle)
            {
                var bun = am.LoadBundleFile(fs, filePath, unpackIfPacked: false)
                    ?? throw new InvalidDataException("번들 파일을 열지 못했습니다.");
                afile = am.LoadAssetsFileFromBundle(bun, 0, loadDeps: false);
            }
            else
            {
                afile = am.LoadAssetsFile(fs, filePath, loadDeps: false);
            }
            if (afile == null)
                throw new InvalidDataException("에셋 파일을 열지 못했습니다.");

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

                if (bytes == null || !IsBeatmapText(bytes)) continue;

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

    /// <summary>
    /// 비트맵 텍스트인지 본문 전체에서 <c>[HitObjects]</c>를 찾아 판단한다. 게임에는 <c>osu file format</c> 줄 없이
    /// <c>//output from TaroNuke's unity editor</c>로 시작하는 비트맵이 많고, 그 [HitObjects]는 1600바이트 뒤에도 있어
    /// 앞부분만 보면 조용히 빠진다.
    /// </summary>
    public static bool IsBeatmapText(ReadOnlySpan<byte> bytes) =>
        bytes[..Math.Min(bytes.Length, 256)].IndexOf((byte)0) < 0 && // 오디오 뱅크 같은 이진 자료는 바로 제외
        bytes.IndexOf("[HitObjects]"u8) >= 0;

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

    public static JacketPixels? LoadCover(SongEntry song)
    {
        if (song.Jacket == null) return null;
        using var file = new UnityAssetFile(song.Jacket.File);
        return file.Read(song.Jacket.Asset);
    }

    public static ParsedChart LoadChart(SongEntry song, ChartSlot slot)
        => OsuBeatmapParser.Parse(song.Id, slot.Difficulty, slot.RawOsuText);

    /// <summary>
    /// 음원을 꺼낸다. 게임이 쓰는 오디오 테이블로 먼저 찾고(<see cref="FmodSoundTable"/>), 표에 없는 몇 곡만 샘플 이름으로 찾는다.
    /// </summary>
    public static SongAudio? ExtractAudioBytes(string gameRoot, SongEntry song)
    {
        if (string.IsNullOrWhiteSpace(gameRoot)) return null;
        string saDir = Path.Combine(gameRoot, "UNBEATABLE_Data", "StreamingAssets");
        if (!Directory.Exists(saDir)) return null;

        return ExtractByTable(saDir, song) is { } found ? found
            : ExtractByName(saDir, song) is { } named ? new SongAudio(named.Bytes, named.Ext)
            : null;
    }

    private static SongAudio? ExtractByTable(string saDir, SongEntry song)
    {
        if (song.SoundKeys.Count == 0) return null;
        // DLC 음원은 .dlc 번들 안에 뱅크째로 들어 있다.
        var dlcs = song.Charts.Where(c => c.IsBundle).Select(c => c.SourceFile).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (string dlc in dlcs)
        {
            try
            {
                foreach (byte[] bank in ReadBundleBanks(dlc))
                {
                    using var stream = new MemoryStream(bank, writable: false);
                    if (ExtractByTable(stream, song) is { } audio) return audio;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"[UnbeatableScanner] DLC 음원 읽기 실패 ({Path.GetFileName(dlc)}): {ex.Message}");
            }
        }

        string master = Path.Combine(saDir, "Master.bank");
        if (!File.Exists(master)) return null;
        try
        {
            using var stream = File.OpenRead(master);
            return ExtractByTable(stream, song);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[UnbeatableScanner] 오디오 테이블 읽기 실패 (Master.bank): {ex.Message}");
            return null;
        }
    }

    private static SongAudio? ExtractByTable(Stream bankStream, SongEntry song)
    {
        if (FmodSoundTable.Open(bankStream) is not { } table) return null;
        foreach (string key in song.SoundKeys)
        {
            if (table.Find(key) is not { } sample) continue;
            if (!FsbLoader.TryLoadFsbFromByteArray(table.ReadSample(sample.Index, sample.Size), out var bank) || bank == null || bank.Samples.Count == 0 ||
                !bank.Samples[0].RebuildAsStandardFileFormat(out byte[]? audio, out string? ext) || audio == null || string.IsNullOrEmpty(ext))
                continue;

            // 이야기용과 아케이드용처럼 같은 음원이 두 번 들어 있는 곡은 크기가 같다.
            var others = song.SoundKeys.Where(k => k != key && table.Find(k) is { } other && other.Size != sample.Size).ToList();
            string? note = others.Count == 0 ? null
                : $"채보 {song.Charts.Count(c => c.SoundKey is { } k && others.Contains(k))}개는 다른 음원을 씁니다({string.Join(", ", others)})";
            return new SongAudio(audio, ext, note);
        }
        return null;
    }

    private static List<byte[]> ReadBundleBanks(string bundlePath)
    {
        var banks = new List<byte[]>();
        var am = new AssetsManager();
        try
        {
            using var fs = File.OpenRead(bundlePath);
            var bun = am.LoadBundleFile(fs, bundlePath, unpackIfPacked: false);
            var afile = am.LoadAssetsFileFromBundle(bun, 0, loadDeps: false);
            foreach (var info in afile.file.GetAssetsOfType(AssetClassID.TextAsset))
            {
                if (am.GetBaseField(afile, info)?["m_Script"].AsByteArray is { } bytes && bytes.AsSpan().StartsWith("RIFF"u8))
                    banks.Add(bytes);
            }
        }
        finally
        {
            am.UnloadAll(true);
        }
        return banks;
    }

    /// <summary>
    /// 맵퍼가 흔히 쓰는 파일 이름(<c>audio.mp3</c>)은 어느 곡인지 알려 주지 않는다. 뱅크에도 <c>audio</c>라는 샘플이 65개 있어
    /// 그대로 맞추면 엉뚱한 곡이 나온다.
    /// </summary>
    public static string AudioStemKey(string? audioFile) =>
        NormalizeKey(Path.GetFileNameWithoutExtension(audioFile ?? "").Trim()) is var key && key is "audio" or "song" or "music" or "bgm" ? "" : key;

    private static (byte[] Bytes, string Ext)? ExtractByName(string saDir, SongEntry song)
    {
        string titleNorm = NormalizeKey(song.Title);
        string stemNorm = AudioStemKey(song.AudioKey);

        (byte[] Bytes, string Ext)? fallback = null;
        foreach (var bankName in new[] { "BGM.bank", "Master.bank" })
        {
            string bankPath = Path.Combine(saDir, bankName);
            if (!File.Exists(bankPath)) continue;

            try
            {
                var exact = SearchBankFile(bankPath, stemNorm, titleNorm, ref fallback);
                if (exact != null)
                    return exact;
            }
            catch (Exception ex)
            {
                // 다음 뱅크 시도
                Trace.TraceWarning($"[UnbeatableScanner] 뱅크 검색 실패 ({bankName}): {ex.Message}");
            }
        }
        return fallback;
    }

    /// <summary>FSB5 헤더에서 전체 블록 길이를 계산한다. 버전·크기 오버플로·남은 파일 길이 초과 시 false.</summary>
    public static bool TryReadFsb5Length(ReadOnlySpan<byte> header, long remainingBytes, out long totalLength)
    {
        totalLength = 0;
        if (header.Length < 24 || !header[..4].SequenceEqual("FSB5"u8))
            return false;

        uint version = BinaryPrimitives.ReadUInt32LittleEndian(header[4..8]);
        if (version > 1)
            return false;

        uint numSamples = BinaryPrimitives.ReadUInt32LittleEndian(header[8..12]);
        if (numSamples == 0)
            return false;

        long headerSize = version == 0 ? 64L : 60L;
        uint sampleHeadersSize = BinaryPrimitives.ReadUInt32LittleEndian(header[12..16]);
        uint nameTableSize = BinaryPrimitives.ReadUInt32LittleEndian(header[16..20]);
        uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(header[20..24]);

        totalLength = headerSize + sampleHeadersSize + nameTableSize + dataSize;
        if (totalLength <= headerSize || totalLength > remainingBytes || totalLength > Array.MaxLength)
            return false;

        return true;
    }

    private static (byte[] Bytes, string Ext)? SearchBankFile(
        string bankPath,
        string stemNorm,
        string titleNorm,
        ref (byte[] Bytes, string Ext)? fallback)
    {
        // 300MB급 .bank 전체를 File.ReadAllBytes + 슬라이스 복사하지 않도록 스트림으로 FSB5 경계만 찾아 해당 블록만 읽는다.
        using var fs = File.OpenRead(bankPath);
        long fileLen = fs.Length;
        byte[] buffer = new byte[64 * 1024];
        byte[] header = new byte[24];
        int carry = 0;
        long bufStart = 0;

        while (fs.Position < fileLen)
        {
            int read = fs.Read(buffer, carry, buffer.Length - carry);
            if (read == 0) break;
            int valid = carry + read;

            int searchFrom = 0;
            bool jumped = false;
            while (searchFrom <= valid - 4)
            {
                int rel = buffer.AsSpan(searchFrom, valid - searchFrom).IndexOf("FSB5"u8);
                if (rel < 0) break;

                long absIdx = bufStart + searchFrom + rel;
                long remaining = fileLen - absIdx;
                if (remaining < 24) return null;

                long resumePos = fs.Position;
                fs.Position = absIdx;
                fs.ReadExactly(header);
                if (TryReadFsb5Length(header, remaining, out long totalLength))
                {
                    fs.Position = absIdx;
                    byte[] fsbBytes = new byte[totalLength];
                    fs.ReadExactly(fsbBytes);
                    FmodSoundBank? bank = null;
                    bool loaded = false;
                    try
                    {
                        loaded = FsbLoader.TryLoadFsbFromByteArray(fsbBytes, out bank) && bank != null;
                    }
                    catch
                    {
                        loaded = false;
                    }

                    if (loaded && bank != null)
                    {
                        var exact = FindSample(bank, stemNorm, titleNorm, ref fallback);
                        if (exact != null)
                            return exact;

                        // 유효한 FSB5 블록 전체를 건너뛰어 오디오 데이터 내부의 우연한 "FSB5" 오탐을 막는다.
                        fs.Position = absIdx + totalLength;
                        bufStart = fs.Position;
                        carry = 0;
                        jumped = true;
                        break;
                    }
                }

                fs.Position = resumePos;
                searchFrom += rel + 4;
            }

            if (jumped) continue;
            carry = Math.Min(3, valid);
            Buffer.BlockCopy(buffer, valid - carry, buffer, 0, carry);
            bufStart = fs.Position - carry;
        }

        return null;
    }

    private static (byte[] Bytes, string Ext)? FindSample(
        FmodSoundBank bank,
        string stemNorm,
        string titleNorm,
        ref (byte[] Bytes, string Ext)? fallback)
    {
        foreach (var sample in bank.Samples)
        {
            string sName = NormalizeKey(sample.Name ?? "");
            if (string.IsNullOrEmpty(sName)) continue;

            bool exact = (!string.IsNullOrEmpty(stemNorm) && sName == stemNorm) ||
                         (!string.IsNullOrEmpty(titleNorm) && titleNorm.Length >= 3 && sName == titleNorm);
            if (exact)
            {
                if (sample.RebuildAsStandardFileFormat(out byte[]? audio, out string? ext) &&
                    audio != null && !string.IsNullOrEmpty(ext))
                {
                    return (audio, ext);
                }
                continue;
            }

            if (fallback == null &&
                ((!string.IsNullOrEmpty(stemNorm) && sName.Contains(stemNorm, StringComparison.Ordinal)) ||
                 (!string.IsNullOrEmpty(titleNorm) && titleNorm.Length >= 3 && sName.Contains(titleNorm, StringComparison.Ordinal))))
            {
                if (sample.RebuildAsStandardFileFormat(out byte[]? fbAudio, out string? fbExt) &&
                    fbAudio != null && !string.IsNullOrEmpty(fbExt))
                {
                    fallback = (fbAudio, fbExt);
                }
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
        var failures = new List<string>();
        var songs = ScanSongs(gameRoot, failures);
        Console.WriteLine($"Total songs: {songs.Count} (total charts: {songs.Sum(s => s.Charts.Count)})");
        foreach (var failure in failures)
            Console.WriteLine($"  [WARN] Unreadable: {failure}");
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
            var export = BmsExporter.Export(chart, song.Title);
            string warnSuffix = string.IsNullOrEmpty(export.WarningText) ? "" : $", WARN={export.WarningText}";
            Console.WriteLine($"  Chart [{slot.Difficulty}] {slot.Name}: BPM={chart.InitialBpm:0.##}, Notes={chart.Notes.Count} (Tap={chart.TapCount}, Hold={chart.HoldCount}), BMS={export.Text.Split('\n').Length} lines{warnSuffix}");
        }
    }
}
