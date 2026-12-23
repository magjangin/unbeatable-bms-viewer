namespace Hwa.Jackets;

/// <summary>왼쪽 곡 목록의 한 줄: 자켓, 제목, 아티스트, 작은 정보(난이도·채보 수·곡 번호).</summary>
public sealed record SongRow(string Title, string? Artist, string? Info, JacketRef? Jacket)
{
    public bool HasArtist => !string.IsNullOrWhiteSpace(Artist);
    public bool HasInfo => !string.IsNullOrWhiteSpace(Info);

    /// <summary>목록에서 글자를 쳐 찾거나 화면 낭독기가 읽을 때 쓰는 이름.</summary>
    public override string ToString() => HasArtist ? $"{Title} - {Artist}" : Title;
}
