using System.Text;

namespace UnbeatableBmsViewer.Services;

/// <summary>
/// 번들/에셋 이름을 Windows에서 안전한 파일/폴더 이름으로 바꾸고, 한 번의 추출 안에서 이름 중복을 피한다.
/// </summary>
public static class FileNameSanitizer
{
    private const int MaxLength = 120;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// 금지 문자(&lt;&gt;:"/\|?* 및 제어 문자)를 '_'로 바꾸고, 끝의 점/공백을 지우며,
    /// 예약어(CON, PRN, AUX, NUL, CONIN$, CONOUT$, COM1~9, LPT1~9)는 앞에 '_'를 붙인다. 비면 <paramref name="fallback"/>.
    /// </summary>
    public static string Sanitize(string? name, string fallback = "untitled")
    {
        var sb = new StringBuilder(name?.Length ?? 0);
        foreach (char c in name ?? string.Empty)
            sb.Append(char.IsControl(c) || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ? '_' : c);

        string result = sb.ToString().Trim();
        if (result.Length > MaxLength)
        {
            int cut = char.IsHighSurrogate(result[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
            result = result[..cut];
        }
        result = result.TrimEnd('.', ' ');

        if (result.Length == 0)
            result = fallback;

        int dot = result.IndexOf('.');
        string stem = dot >= 0 ? result[..dot] : result;
        if (ReservedNames.Contains(stem.TrimEnd(' ')))
            result = "_" + result;

        return result;
    }

    /// <summary>
    /// 확장자를 붙인 안전한 파일 이름을 만들고, <paramref name="usedNames"/>에 이미 있으면 "이름 (2).bms" 식으로 번호를 붙인다.
    /// <paramref name="usedNames"/>는 대소문자 무시 집합이어야 하며, 결과가 추가된다.
    /// </summary>
    public static string MakeUniqueFileName(string? name, string extension, ISet<string> usedNames, string fallback = "untitled")
    {
        string stem = Sanitize(name, fallback);
        string candidate = stem + extension;
        for (int n = 2; !usedNames.Add(candidate); n++)
            candidate = $"{stem} ({n}){extension}";
        return candidate;
    }

    public static HashSet<string> CreateNameSet() => new(StringComparer.OrdinalIgnoreCase);
}
