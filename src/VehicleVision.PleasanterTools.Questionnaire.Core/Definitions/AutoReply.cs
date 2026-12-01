namespace VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;

/// <summary>回答者へ送る自動返信メールの設定（Issue #189）。</summary>
/// <remarks>
/// <para>
/// **定義の側に持つ。** 件名と本文は回答者に見える文言で、多言語で持ち、
/// **公開した版で固定される**（<c>_documents/データモデル設計.md</c> 1 章）。
/// 受付期間や回答数の上限のような「運用の設定」とは性質が違う。
/// </para>
/// <para>
/// ⚠️ **既定は無効。** 何も設定しなければ 1 通も出ない。
/// **完全匿名が前提のアプリで、回答者のメールアドレスを扱う唯一の機能**なので、
/// 有効にしたことが定義に明示されていない限り送らない。
/// </para>
/// <para>
/// **宛先は「メール形式の設問への回答」から採る。** アンケートに宛先を書く欄が無ければ
/// 送りようが無く、**こちらで勝手に集める経路も作らない。**
/// </para>
/// </remarks>
public sealed record AutoReplySettings
{
    /// <summary>自動返信を送るか。</summary>
    public bool Enabled { get; init; }

    /// <summary>宛先にする設問。**メール形式（<see cref="TextFormat.Email"/>）に限る。**</summary>
    /// <remarks>
    /// **未回答なら送らない。** 任意の設問を指定してもよく、答えた人にだけ届く。
    /// </remarks>
    public string? ToQuestionId { get; init; }

    /// <summary>件名。</summary>
    public LocalizedText? Subject { get; init; }

    /// <summary>本文。**平文。** 書式は持たない。</summary>
    /// <remarks>
    /// **HTML にしない**（<c>OutgoingMail</c>）。管理者が書いた文面と回答のコピーが
    /// そのまま入るので、逃がし漏れが即そのまま差し込みになる経路を作らない。
    /// </remarks>
    public LocalizedText? Body { get; init; }

    /// <summary>指定した選択肢の回答者だけに付ける追記。</summary>
    public AutoReplyConditionalBody? ConditionalBody { get; init; }

    /// <summary>共通の差出人ドメインを使うローカル部。空なら共通アドレスを使用する。</summary>
    public string? FromLocalPart { get; init; }

    /// <summary>差出人の表示名。</summary>
    public LocalizedText? FromName { get; init; }

    /// <summary>返信先。**未設定なら全体設定を使う。**</summary>
    public string? ReplyToAddress { get; init; }

    /// <summary>BCC。**未設定なら付けない。**</summary>
    /// <remarks>
    /// 回答者の宛先と、本文へ差し込んだ回答のコピーがこの宛先へ届く。
    /// **完全匿名の回答から個人を指す値が外へ出る設定**なので、既定は無効。
    /// </remarks>
    public string? BccAddress { get; init; }

    /// <summary>再編集リンクの有効日数。**既定は 7 日。**</summary>
    /// <remarks>
    /// **受付期間の終了を超えない。受付を止めたら即失効する**（送る側・引き換える側で担保）。
    /// </remarks>
    public int EditLinkDays { get; init; } = DefaultEditLinkDays;

    /// <summary>再編集リンクの既定の有効日数。</summary>
    public const int DefaultEditLinkDays = 7;

    /// <summary>指定できる有効日数の上限。**永久に生きるリンクを作らせない。**</summary>
    public const int MaxEditLinkDays = 365;
}
