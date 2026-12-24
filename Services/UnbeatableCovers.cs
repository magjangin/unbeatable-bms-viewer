using System.Diagnostics;
using Hwa.Jackets;

namespace UnbeatableBmsViewer.Services;

public sealed record SongCover(JacketRef Jacket, string? Artist);

/// <summary>
/// 게임의 곡 표에서 비트맵(TextAsset)과 자켓(Sprite), 그리고 음원을 고르는 곡 이름의 짝을 읽는다. 본편은 <c>resources.assets</c>의 <c>BeatmapIndex</c>,
/// DLC는 각 <c>.dlc</c> 번들의 <c>DlcSongIndex</c>이고 곡 한 개의 칸 순서는 같다(<c>Rhythm.BeatmapIndex.Song</c>).
/// </summary>
public static class UnbeatableCovers
{
    public static void Collect(
        string path,
        IDictionary<(string File, long PathId), SongCover> covers,
        IDictionary<(string File, long PathId), string> soundKeys)
    {
        try
        {
            using var file = new UnityAssetFile(path);
            foreach (var (_, data) in file.ReadBehaviours())
            {
                if (!IsNamed(data, "BeatmapIndex"u8) && !IsNamed(data, "DlcSongIndex"u8)) continue;
                foreach (var (name, beatmaps, cover, artist) in Parse(data))
                {
                    foreach (long beatmap in beatmaps) soundKeys.TryAdd((path, beatmap), name);
                    if (cover == 0) continue;
                    var found = new SongCover(new JacketRef(path, $"#{cover}"), artist);
                    foreach (long beatmap in beatmaps) covers.TryAdd((path, beatmap), found);
                }
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[UnbeatableCovers] {Path.GetFileName(path)}의 곡 표를 읽지 못했습니다: {ex.Message}"); // 자켓과 음원 짝 없이 보여 준다.
        }
    }

    private static bool IsNamed(ReadOnlySpan<byte> data, ReadOnlySpan<byte> name) =>
        data.Length > name.Length + 4 && data[0] == name.Length && data[4..].StartsWith(name);

    /// <summary>곡마다 (게임 안의 이름, 비트맵 PathId들, 자켓 PathId(없으면 0), 그린 사람)</summary>
    public static List<(string Name, long[] Beatmaps, long Cover, string? Artist)> Parse(ReadOnlySpan<byte> data)
    {
        var result = new List<(string, long[], long, string?)>();
        var r = new BehaviourReader(data);
        r.Text(); // m_Name
        for (int songs = r.Count(); songs > 0; songs--)
        {
            string name = r.Text();
            r.Text();  // stageScene
            r.Skip(4); // forceStageScene
            var beatmaps = new List<long>();
            for (int n = r.Count(); n > 0; n--)
            {
                var (file, id) = r.Pointer();
                r.Text(); // difficulty
                if (file == 0 && id != 0) beatmaps.Add(id);
            }
            r.Skip(12); // category, visibleInArcade, previewStartTime
            var cover = r.Pointer();
            string artist = r.Text().Trim();
            r.Skip(12 + 12 + 4); // hqVideo, lqVideo, videoStartTime
            r.Text(); // extraInfos
            r.Text(); // gameVersion
            result.Add((name, beatmaps.ToArray(), cover.File == 0 ? cover.PathId : 0, artist.Length > 0 ? artist : null));
        }
        return result;
    }
}
