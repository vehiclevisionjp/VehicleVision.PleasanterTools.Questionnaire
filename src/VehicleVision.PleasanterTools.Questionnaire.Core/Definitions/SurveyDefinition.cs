using System.Collections.Immutable;

namespace VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;

/// <summary>公開時に固めたアンケート定義のスナップショット。</summary>
/// <remarks>
/// **不変。** 編集は下書き側で行い、公開するまで実行へ影響させない。
/// 回答レコードは <see cref="Version"/> を持ち、どの定義で作られたかを残す
/// （<c>_documents/データモデル設計.md</c> 1 章）。
/// </remarks>
public sealed record SurveyDefinition
{
    public required string SurveyId { get; init; }

    /// <summary>この定義の版。回答レコードへ記録する。</summary>
    public required int Version { get; init; }

    public required LocalizedText Title { get; init; }

    /// <summary>要求した言語の文言が無いときに表示する言語。</summary>
    public string FallbackLanguage { get; init; } = LocalizedText.DefaultLanguage;

    public LocalizedText? Description { get; init; }

    /// <summary>アンケートの説明を安全な Markdown のブロックへ変換したもの。</summary>
    public IReadOnlyDictionary<string, ImmutableArray<NoteBlock>>? DescriptionBlocks =>
        ParseMarkdown(Description);

    public ImmutableArray<Page> Pages { get; init; } = [];

    /// <summary>回答画面の表示モード。</summary>
    public DisplayMode DisplayMode { get; init; } = DisplayMode.Paged;

    /// <summary>進捗バーを出すか。</summary>
    public bool ShowProgress { get; init; } = true;

    /// <summary>送信後に出す文言。</summary>
    public LocalizedText? ConfirmationMessage { get; init; }

    /// <summary>送信後に出す本文を、安全な書式へ変換したもの。</summary>
    /// <remarks>
    /// **画面はこちらだけを記法として扱う。** 原文は
    /// <see cref="ConfirmationMessage"/> だけに置き、構造との二重管理を避ける。
    /// </remarks>
    public IReadOnlyDictionary<string, ImmutableArray<NoteBlock>>? ConfirmationBlocks =>
        ParseMarkdown(ConfirmationMessage);

    /// <summary>回答の編集を許すか。</summary>
    public bool AllowEditingAfterSubmit { get; init; } = true;

    /// <summary>回答画面の見た目（Issue #56）。**<c>null</c> なら既定の見た目。**</summary>
    /// <remarks>
    /// <para>
    /// **<c>null</c> を「既定」の意味で残す。** 空の <see cref="SurveyTheme"/> を
    /// 既定値にすると、テーマを一度も触っていない定義の JSON にも
    /// <c>theme</c> が載ってしまい、**公開済みの版の JSON が版ごとに変わる。**
    /// </para>
    /// <para>
    /// **回答画面へ渡す前に <see cref="SurveyTheme.Sanitized"/> を通すこと。**
    /// </para>
    /// </remarks>
    public SurveyTheme? Theme { get; init; }

    /// <summary>回答者への自動返信メール（Issue #189）。**<c>null</c> なら送らない。**</summary>
    /// <remarks>
    /// **<c>null</c> を「送らない」の意味で残す**（<see cref="Theme"/> と同じ理由）。
    /// 空の <see cref="AutoReplySettings"/> を既定にすると、一度も触っていない定義の
    /// JSON にも <c>autoReply</c> が載り、**公開済みの版の JSON が版ごとに変わる。**
    /// </remarks>
    public AutoReplySettings? AutoReply { get; init; }

    /// <summary>回答後に配る資産の引換券の期限（Issue #318）。</summary>
    /// <remarks><c>null</c> は「回答から 30 日」の既定値として扱う。</remarks>
    public AssetDeliverySettings? AssetDelivery { get; init; }

    /// <summary>ルックアップ定義（Issue #813・仕様書 3.1 節）。**<c>null</c> なら無い。**</summary>
    /// <remarks>
    /// <para>
    /// **<c>null</c> を「無い」の意味で残す**（<see cref="Theme"/> と同じ理由）。
    /// 空の配列を既定にすると、一度も触っていない定義の JSON にも <c>lookups</c> が載り、
    /// **公開済みの版の JSON が版ごとに変わる。**
    /// </para>
    /// <para>
    /// 資格情報の平文・暗号文は含めない（<see cref="LookupDefinition.CredentialId"/> は参照だけ）。
    /// 読むときは <see cref="GetLookups"/> を使う。
    /// </para>
    /// </remarks>
    public ImmutableArray<LookupDefinition>? Lookups { get; init; }

    /// <summary>ルックアップ定義を返す。無ければ空。</summary>
    public ImmutableArray<LookupDefinition> GetLookups() =>
        Lookups is { IsDefault: false } lookups ? lookups : [];

    /// <summary>全ページの設問を順に返す。</summary>
    public IEnumerable<Question> AllQuestions => Pages.SelectMany(page => page.Questions);

    /// <summary>指定した ID の設問を返す。無ければ <c>null</c>。</summary>
    public Question? FindQuestion(string questionId) =>
        AllQuestions.FirstOrDefault(question => question.QuestionId == questionId);

    private static IReadOnlyDictionary<string, ImmutableArray<NoteBlock>>? ParseMarkdown(LocalizedText? source)
    {
        if (source is null)
        {
            return null;
        }

        var byLanguage = new Dictionary<string, ImmutableArray<NoteBlock>>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var language in source.Languages)
        {
            var blocks = Text.NoteMarkup.Parse(source.Get(language));
            if (blocks.Length > 0)
            {
                byLanguage[language] = blocks;
            }
        }

        return byLanguage.Count > 0 ? byLanguage : null;
    }

}

/// <summary>回答画面の表示モード。</summary>
public enum DisplayMode
{
    /// <summary>ページ単位で表示する。</summary>
    Paged,

    /// <summary>1 問ずつ表示する。</summary>
    OneQuestionPerPage,
}
