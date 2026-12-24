using System.Collections.Immutable;
using VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;

namespace VehicleVision.PleasanterTools.Questionnaire.Core.Localization;

/// <summary>本アプリが画面に出せる言語。</summary>
/// <remarks>
/// <para>
/// <see cref="LocalizedText.DefaultLanguage"/> はデータの既定。
/// アンケートの中身は <see cref="SurveyDefinition.FallbackLanguage"/> で
/// アンケートごとの落とし先を選べる。
/// </para>
/// <para>
/// **ここに無い言語は「指定されなかった」ものとして扱う。** 例外にしない。
/// 言語の指定は誰でも自由に書ける値なので、
/// **知らない値が来たときに落ちる作りにすると、そこが攻撃面になる。**
/// </para>
/// </remarks>
public static class SupportedLanguages
{
    /// <summary>選べる言語。**先頭が既定。**</summary>
    public static readonly ImmutableArray<string> All =
        [LocalizedText.DefaultLanguage, "en", "zh", "de", "ko", "es", "vi"];

    /// <summary>未翻訳・未指定のときに使う言語。</summary>
    public const string Default = LocalizedText.DefaultLanguage;

    /// <summary>対応している言語か。</summary>
    public static bool IsSupported(string? language) => Normalize(language) is not null;

    /// <summary>言語タグを本アプリの言語コードへ寄せる。対応していなければ <c>null</c>。</summary>
    /// <remarks>
    /// **地域まで見ない。** <c>en-US</c> も <c>en-GB</c> も <c>en</c> として扱う。
    /// 文言を地域ごとに分けると、翻訳の抜けを見つけるのが一気に難しくなる。
    /// </remarks>
    public static string? Normalize(string? languageTag)
    {
        if (string.IsNullOrWhiteSpace(languageTag))
        {
            return null;
        }

        var primary = languageTag.Trim();
        var separator = primary.IndexOfAny(['-', '_']);
        if (separator >= 0)
        {
            primary = primary[..separator];
        }

        foreach (var supported in All)
        {
            if (string.Equals(primary, supported, StringComparison.OrdinalIgnoreCase))
            {
                return supported;
            }
        }

        return null;
    }

    /// <summary>Pleasanter の言語コードを本アプリの言語コードへ読み替える。</summary>
    /// <remarks>
    /// Pleasanter はベトナム語を <c>vn</c> と表すが、ブラウザは ISO 639-1 の
    /// <c>vi</c> を返す。**この境界以外では常に <c>vi</c> を使う。**
    /// </remarks>
    public static string? FromPleasanterLanguage(string? languageTag)
    {
        if (string.IsNullOrWhiteSpace(languageTag))
        {
            return null;
        }

        var primary = languageTag.Trim();
        var separator = primary.IndexOfAny(['-', '_']);
        if (separator >= 0)
        {
            primary = primary[..separator];
        }

        return string.Equals(primary, "vn", StringComparison.OrdinalIgnoreCase)
            ? "vi"
            : Normalize(languageTag);
    }

    /// <summary>本アプリの言語コードを Pleasanter の言語コードへ読み替える。</summary>
    /// <remarks>
    /// Pleasanter へ渡す直前だけ <c>vi</c> を <c>vn</c> にする。対応外の値を
    /// Pleasanter へ渡さないため、正規化できない値は <c>null</c> を返す。
    /// </remarks>
    public static string? ToPleasanterLanguage(string? languageTag) =>
        Normalize(languageTag) is { } language
            ? language == "vi" ? "vn" : language
            : null;
}
