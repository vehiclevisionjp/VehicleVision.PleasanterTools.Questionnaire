using VehicleVision.PleasanterTools.Questionnaire.Core.Localization;

namespace VehicleVision.PleasanterTools.Questionnaire.Core.Tests.Localization;

public class SupportedLanguagesTests
{
    [Theory]
    [InlineData("ja", "ja")]
    [InlineData("en", "en")]
    [InlineData("zh", "zh")]
    [InlineData("de", "de")]
    [InlineData("ko", "ko")]
    [InlineData("es", "es")]
    [InlineData("vi", "vi")]
    [InlineData("EN", "en")]
    [InlineData("en-US", "en")]
    [InlineData("ja-JP", "ja")]
    [InlineData("zh-Hans", "zh")]
    [InlineData("en_GB", "en")]
    [InlineData("  en-us  ", "en")]
    public void 地域を落として言語コードに寄せる(string tag, string expected)
    {
        Assert.Equal(expected, SupportedLanguages.Normalize(tag));
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void 対応していない言語はnullになる(string? tag)
    {
        // **例外にしない。** 言語の指定は誰でも自由に書ける値なので、
        // 知らない値で落ちる作りにするとそこが攻撃面になる
        Assert.Null(SupportedLanguages.Normalize(tag));
    }

    [Fact]
    public void 未翻訳の落とし先はjaになる()
    {
        // **未翻訳のときの落とし先は ja**（LocalizedText.DefaultLanguage）
        Assert.Equal("ja", SupportedLanguages.Default);
    }

    [Fact]
    public void 既定の言語が選択肢の先頭にある()
    {
        Assert.Equal(SupportedLanguages.Default, SupportedLanguages.All[0]);
    }

    [Theory]
    [InlineData("vi", "vn")]
    [InlineData("vi-VN", "vn")]
    [InlineData("ja", "ja")]
    [InlineData("fr", null)]
    public void Pleasanterへ渡すときだけベトナム語を読み替える(string language, string? expected)
    {
        Assert.Equal(expected, SupportedLanguages.ToPleasanterLanguage(language));
    }

    [Theory]
    [InlineData("vn", "vi")]
    [InlineData("vn-VN", "vi")]
    [InlineData("ja", "ja")]
    [InlineData("fr", null)]
    public void Pleasanterから受け取るときだけベトナム語を読み替える(string language, string? expected)
    {
        Assert.Equal(expected, SupportedLanguages.FromPleasanterLanguage(language));
    }
}
