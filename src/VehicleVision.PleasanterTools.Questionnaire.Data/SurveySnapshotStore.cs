using System.Data.Common;
using Dapper;
using VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;
using VehicleVision.PleasanterTools.Questionnaire.Core.Mapping;

namespace VehicleVision.PleasanterTools.Questionnaire.Data;

/// <summary>公開済みのスナップショットを DB から読む。</summary>
/// <remarks>
/// **<c>SurveyVersions</c> は消さない。** 過去の回答を解釈するために要る
/// （<c>_documents/データモデル設計.md</c> 6 章）。
/// </remarks>
public sealed class SurveySnapshotStore(IDbConnectionFactory connectionFactory) : ISurveySnapshotStore
{
    // ⚠️ **SELECT の並びと同じ順にすること。** Dapper は引数なしの構築子を持たない
    // レコードを、列の並びどおりの構築子で組み立てる。**並びがずれると実行時に落ちる**
    // （手元の単体試験では気付けない。DB が要る）
    private sealed record Row(
        string DefinitionJson,
        string MappingJson,
        long AssetHistorySiteId,
        string? AssetHistoryMappingJson,
        long PleasanterSiteId,
        string? ResponseJsonColumn);

    /// <summary>SQL を組み立てる。**識別子は角括弧で囲む。**</summary>
    private CommandDefinition Sql(
        string sql,
        object? parameters = null,
        CancellationToken cancellationToken = default) =>
        new(SqlDialect.Format(connectionFactory.Provider, sql),
            parameters,
            cancellationToken: cancellationToken);

    public async Task<SurveySnapshot?> FindAsync(
        Guid surveyId,
        int version,
        CancellationToken cancellationToken = default)
    {
        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var row = await connection.QueryFirstOrDefaultAsync<Row>(Sql(
            "SELECT v.[DefinitionJson], v.[MappingJson], "
            + "       v.[AssetHistorySiteId], v.[AssetHistoryMappingJson], "
            + "       s.[PleasanterSiteId], s.[ResponseJsonColumn] "
            + "FROM [SurveyVersions] v "
            + "JOIN [Surveys] s ON s.[SurveyId] = v.[SurveyId] "
            + "WHERE v.[SurveyId] = @SurveyId AND v.[Version] = @Version",
            new { SurveyId = surveyId, Version = version },
            cancellationToken: cancellationToken)).ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        var definition = SurveyJson.Deserialize<SurveyDefinition>(row.DefinitionJson);
        var mapping = SurveyJson.Deserialize<MappingDefinition>(row.MappingJson);
        var assetHistoryMapping = string.IsNullOrWhiteSpace(row.AssetHistoryMappingJson)
            ? null
            : SurveyJson.Deserialize<MappingDefinition>(row.AssetHistoryMappingJson);

        // **読めない版は「無い」として扱う。** 送信ワーカーがデッドレターへ回す
        if (definition is null || mapping is null)
        {
            return null;
        }

        // **見た目の値は、回答画面へ渡す前にここで形を検査する**（Issue #56）。
        // 版は不変なので直せない。**検査を足す前に固まった版**や、
        // DB を直接書き換えられた版が、そのまま回答者のブラウザへ届くのを止める。
        // **公開済みの版そのものは書き換えない。** 読むたびに落とすだけ
        var theme = definition.Theme?.Sanitized();
        definition = definition with { Theme = theme is null || theme.IsDefault ? null : theme };

        return new SurveySnapshot(
            definition,
            mapping,
            row.PleasanterSiteId,
            row.ResponseJsonColumn,
            row.AssetHistorySiteId,
            assetHistoryMapping);
    }

    public async Task<IReadOnlyList<SurveyVersionSummary>> ListAsync(
        Guid surveyId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        // ⚠️ **SELECT の並びは `SurveyVersionSummary` の構築子と同じ順**（`Row` と同じ理由）
        var rows = await connection.QueryAsync<SurveyVersionSummary>(Sql(
            "SELECT [Version], [PublishedAt] FROM [SurveyVersions] "
            + "WHERE [SurveyId] = @SurveyId ORDER BY [Version] DESC",
            new { SurveyId = surveyId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);

        return [.. rows];
    }
}

/// <summary>アンケートと公開済みの版を書き込む。</summary>
public interface ISurveyRepository
{
    /// <summary>アンケートを作る、または更新する。</summary>
    Task SaveAsync(SurveyRecord survey, CancellationToken cancellationToken = default);

    /// <summary>公開して版を固める。**不変なので、同じ版を上書きしない。**</summary>
    Task PublishAsync(
        Guid surveyId,
        int version,
        SurveyDefinition definition,
        MappingDefinition mapping,
        Guid? publishedBy,
        CancellationToken cancellationToken = default);

    Task PublishWithAssetHistoryAsync(
        Guid surveyId,
        int version,
        SurveyDefinition definition,
        MappingDefinition mapping,
        Guid? publishedBy,
        long assetHistorySiteId,
        MappingDefinition? assetHistoryMapping,
        int? publishedDraftRevision = null,
        CancellationToken cancellationToken = default) =>
        PublishAsync(surveyId, version, definition, mapping, publishedBy, cancellationToken);

    /// <summary>公開用 ID からアンケートを引く。回答画面が使う。</summary>
    Task<SurveyRecord?> FindByPublicIdAsync(
        string publicId,
        CancellationToken cancellationToken = default);

    /// <summary>内部 ID からアンケートを引く。管理画面が使う。</summary>
    Task<SurveyRecord?> FindBySurveyIdAsync(
        Guid surveyId,
        CancellationToken cancellationToken = default);

    /// <summary>回答数が上限に達したので受付を止める（Issue #53）。</summary>
    /// <returns>このとき止めたなら <c>true</c>。既に止まっていたなら <c>false</c>。</returns>
    /// <remarks>
    /// <para>
    /// **1 文の <c>UPDATE</c> で行う。** 受け付けるたびに走る処理なので、
    /// 読んでから書くと同時の受付どうしで踏み合う。
    /// </para>
    /// <para>
    /// **公開中の行だけを止める**（<c>Status</c> を条件に入れてある）。
    /// これで 2 つのことが同時に守られる。
    /// **手で止めた理由を上書きしない**（既に停止中なら 0 行）ことと、
    /// **下書きへ戻したアンケートを勝手に停止中にしない**こと。
    /// </para>
    /// <para>
    /// **止めるだけで、再開はしない**（<c>_documents/データモデル設計.md</c> 2.1）。
    /// </para>
    /// </remarks>
    Task<bool> SuspendForResponseLimitAsync(
        Guid surveyId,
        CancellationToken cancellationToken = default);

    /// <summary>テスト公開までの書き込み先を変更し、旧サイトとの対応を捨てる。</summary>
    Task<PleasanterSiteUpdateResult> UpdatePleasanterSiteIdAsync(
        Guid surveyId,
        long pleasanterSiteId,
        CancellationToken cancellationToken = default);
}

/// <summary>Pleasanter サイト ID の変更結果。</summary>
public enum PleasanterSiteUpdateResult
{
    Updated,
    NotFound,
    NotEditable,
    PendingResponses,
}

/// <summary>アンケートの 1 行。</summary>
/// <param name="IsTemplate">
/// テンプレートか（Issue #58）。
///
/// **テンプレートは Pleasanter のサイトを持たない**ので、
/// <see cref="PleasanterSiteId"/> は 0 が入っている。公開も停止もできない
/// （<c>AdminSurveyEndpoints</c> で断る）。
/// </param>
/// <param name="ResponseLimit">
/// 受け付ける回答の上限。<c>null</c> なら上限なし。
/// **数えるのは <c>ResponseTokens</c> の行**（<see cref="IResponseTokenStore.CountAcceptedAsync"/>）。
/// </param>
/// <param name="SuspendedReason">
/// 止まっている理由（<see cref="SurveySuspendedReason"/>）。**止まっていなければ <c>null</c>。**
/// </param>
/// <param name="SuspendedAt">止めた時刻（UTC）。</param>
/// <param name="RequireProofOfWork">
/// 回答の送信に proof-of-work を課すか（Issue #66）。**既定は有効。**
///
/// **定義ではなく運用の設定。** 切り替えても公開し直す必要は無い
/// （<c>ResponseLimit</c> や <c>AcceptFrom</c> と同じ扱い）。
///
/// **切っても送信チケット・最短時間・honeypot は外れない。**
/// 外れるのは proof-of-work だけ。
/// </param>
/// <param name="AllowDraft">
/// 回答の下書きを端末へ残すか（Issue #59）。
///
/// ⚠️ **既定は無効。** 端末は共有され得る（店頭のタブレット、社内の共用 PC）。
/// **黙って端末へ残すと、次に使う人が前の人の回答を見る。**
///
/// **サーバへは送らない。** 下書きは端末の中だけに置く。
/// </param>
/// <param name="AllowEmbedding">
/// 回答画面を、運用側が許可した親サイトへ埋め込んでよいか（Issue #334）。
/// **既定は無効。** 公開し直さずに停止できる可変の運用設定。
/// </param>
/// <param name="ArchivedAt">アーカイブした時刻（UTC）。アーカイブしていなければ <c>null</c>。</param>
public sealed record SurveyRecord(
    Guid SurveyId,
    string PublicId,
    string Title,
    long PleasanterSiteId,
    string? ResponseJsonColumn,
    int Status,
    int? PublishedVersion,
    DateTime? AcceptFrom = null,
    DateTime? AcceptTo = null,
    int? ResponseLimit = null,
    bool IsTemplate = false,
    int? SuspendedReason = null,
    DateTime? SuspendedAt = null,
    bool RequireProofOfWork = true,
    bool AllowDraft = false,
    bool AllowEmbedding = false,
    DateTime? ArchivedAt = null);

/// <summary>アンケートの状態。</summary>
public enum SurveyStatus
{
    /// <summary>下書き。**公開していないので回答できない。**</summary>
    Draft = 0,

    /// <summary>公開中。</summary>
    Published = 1,

    /// <summary>停止中。理由は <c>SuspendedReason</c>。</summary>
    Suspended = 2,

    /// <summary>テスト公開中。回答は Pleasanter へ送るが、本番件数には含めない。</summary>
    TestPublished = 3,
}

/// <summary>受付を止めている理由。</summary>
/// <remarks>
/// <para>
/// **「管理者が手で止めた」と「閾値で自動停止した」を区別する**
/// （<c>_documents/データモデル設計.md</c> 2.1）。区別が付かないと、
/// 管理画面で「なぜ止まっているのか」が分からない。
/// </para>
/// <para>
/// **0 を使わない。** 列は <c>NULL</c> 可で、<c>NULL</c> が「止まっていない」を表す。
/// 0 を割り当てると、既定値と「手で止めた」が見分けられなくなる。
/// </para>
/// </remarks>
public enum SurveySuspendedReason
{
    /// <summary>管理者が手で止めた。**人が再開する。**</summary>
    Manual = 1,

    /// <summary>回答数が上限に達したので自動で止めた。</summary>
    /// <remarks>
    /// **勝手に再開しない**（<c>_documents/データモデル設計.md</c> 2.1）。
    /// 上限を引き上げるか、そのまま終わらせるかは人が決める。
    /// </remarks>
    ResponseLimitReached = 2,
}

/// <summary>Dapper を使った実装。</summary>
public sealed class SurveyRepository(IDbConnectionFactory connectionFactory) : ISurveyRepository
{
    private sealed record SiteDestinationRow(int Status, long PleasanterSiteId);

    /// <remarks>
    /// **<c>IsTemplate</c> は書かない**（Issue #58）。
    /// テンプレートかどうかは作るときに決まるもので、
    /// ここで書くと、テンプレートの行を読んで書き戻した拍子に旗が落ちる。
    /// テンプレートを作るのは <see cref="ISurveyDraftStore.SaveAsTemplateAsync"/> だけ。
    /// </remarks>
    /// <summary>
    /// 呼び出し側から受け取った時刻を、DB へ渡す形にする（Issue #1152）。**未設定はそのまま。**
    /// </summary>
    /// <remarks>
    /// **ここで必ず <see cref="DbTime.ForDb"/> を通す。** 管理画面の受付期間は
    /// <see cref="DateTimeOffset.UtcDateTime"/>（種別が <see cref="DateTimeKind.Utc"/>）で届く。
    /// そのまま Npgsql へ渡すと <c>timestamptz</c> として送られ、
    /// 時間帯を持たない列へは**セッションの時間帯へ変換してから**格納される。
    /// サーバが <c>Asia/Tokyo</c> だと 9 時間ずれる。
    /// 呼び出し側の作法に頼らず、書き込む側で揃える。
    /// </remarks>
    private static DateTime? ForDb(DateTime? value) =>
        value is { } present ? DbTime.ForDb(present) : null;

    public async Task SaveAsync(SurveyRecord survey, CancellationToken cancellationToken = default)
    {
        var now = DbTime.UtcNowTruncated();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        var updated = await connection.ExecuteAsync(Sql(
            "UPDATE [Surveys] SET "
            + "  [PublicId] = @PublicId, [Title] = @Title, "
            + "  [PleasanterSiteId] = @PleasanterSiteId, "
            + "  [ResponseJsonColumn] = @ResponseJsonColumn, "
            + "  [Status] = @Status, [PublishedVersion] = @PublishedVersion, "
            + "  [AcceptFrom] = @AcceptFrom, [AcceptTo] = @AcceptTo, "
            + "  [ResponseLimit] = @ResponseLimit, "
            + "  [SuspendedReason] = @SuspendedReason, [SuspendedAt] = @SuspendedAt, "
            // **旗も書く**（Issue #66）。管理画面の公開設定はここを通る
            + "  [RequireProofOfWork] = @RequireProofOfWork, "
            + "  [AllowDraft] = @AllowDraft, "
            + "  [AllowEmbedding] = @AllowEmbedding, "
            + "  [ArchivedAt] = @ArchivedAt, "
            + "  [UpdatedAt] = @Now "
            + "WHERE [SurveyId] = @SurveyId",
            new
            {
                survey.SurveyId,
                survey.PublicId,
                survey.Title,
                survey.PleasanterSiteId,
                survey.ResponseJsonColumn,
                survey.Status,
                survey.PublishedVersion,
                AcceptFrom = ForDb(survey.AcceptFrom),
                AcceptTo = ForDb(survey.AcceptTo),
                survey.ResponseLimit,
                survey.SuspendedReason,
                SuspendedAt = ForDb(survey.SuspendedAt),
                survey.RequireProofOfWork,
                survey.AllowDraft,
                survey.AllowEmbedding,
                ArchivedAt = ForDb(survey.ArchivedAt),
                Now = now,
            },
            cancellationToken: cancellationToken)).ConfigureAwait(false);

        if (updated > 0)
        {
            return;
        }

        await connection.ExecuteAsync(Sql(
            "INSERT INTO [Surveys] "
            + "  ([SurveyId], [PublicId], [Title], [PleasanterSiteId], "
            + "   [ResponseJsonColumn], [Status], [PublishedVersion], "
            + "   [AcceptFrom], [AcceptTo], [ResponseLimit], "
            + "   [SuspendedReason], [SuspendedAt], [RequireProofOfWork], [AllowDraft], "
            + "   [AllowEmbedding], [ArchivedAt], "
            + "   [CreatedAt], [UpdatedAt]) "
            + "VALUES (@SurveyId, @PublicId, @Title, @PleasanterSiteId, "
            + "        @ResponseJsonColumn, @Status, @PublishedVersion, "
            + "        @AcceptFrom, @AcceptTo, @ResponseLimit, "
            + "        @SuspendedReason, @SuspendedAt, @RequireProofOfWork, @AllowDraft, "
            + "        @AllowEmbedding, @ArchivedAt, "
            + "        @Now, @Now)",
            new
            {
                survey.SurveyId,
                survey.PublicId,
                survey.Title,
                survey.PleasanterSiteId,
                survey.ResponseJsonColumn,
                survey.Status,
                survey.PublishedVersion,
                AcceptFrom = ForDb(survey.AcceptFrom),
                AcceptTo = ForDb(survey.AcceptTo),
                survey.ResponseLimit,
                survey.SuspendedReason,
                SuspendedAt = ForDb(survey.SuspendedAt),
                survey.RequireProofOfWork,
                survey.AllowDraft,
                survey.AllowEmbedding,
                ArchivedAt = ForDb(survey.ArchivedAt),
                Now = now,
            },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    public async Task PublishAsync(
        Guid surveyId,
        int version,
        SurveyDefinition definition,
        MappingDefinition mapping,
        Guid? publishedBy,
        CancellationToken cancellationToken = default) =>
        await PublishWithAssetHistoryAsync(
            surveyId,
            version,
            definition,
            mapping,
            publishedBy,
            0,
            null,
            null,
            cancellationToken).ConfigureAwait(false);

    public async Task PublishWithAssetHistoryAsync(
        Guid surveyId,
        int version,
        SurveyDefinition definition,
        MappingDefinition mapping,
        Guid? publishedBy,
        long assetHistorySiteId,
        MappingDefinition? assetHistoryMapping,
        int? publishedDraftRevision = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        // **版は不変。** 既にある版は上書きしない
        var exists = await connection.ExecuteScalarAsync<int>(Sql(
            "SELECT COUNT(*) FROM [SurveyVersions] "
            + "WHERE [SurveyId] = @SurveyId AND [Version] = @Version",
            new { SurveyId = surveyId, Version = version },
            cancellationToken: cancellationToken)).ConfigureAwait(false);

        if (exists > 0)
        {
            throw new InvalidOperationException(
                $"版 {version} は既に公開されている。版は不変なので上書きしない");
        }

        await connection.ExecuteAsync(Sql(
            "INSERT INTO [SurveyVersions] "
            + "  ([SurveyId], [Version], [DefinitionJson], [MappingJson], "
            + "   [AssetHistorySiteId], [AssetHistoryMappingJson], [PublishedAt], [PublishedBy]) "
            + "VALUES (@SurveyId, @Version, @DefinitionJson, @MappingJson, "
            + "        @AssetHistorySiteId, @AssetHistoryMappingJson, @Now, @PublishedBy)",
            new
            {
                SurveyId = surveyId,
                Version = version,
                DefinitionJson = SurveyJson.Serialize(definition),
                MappingJson = SurveyJson.Serialize(mapping),
                AssetHistorySiteId = assetHistorySiteId,
                AssetHistoryMappingJson = assetHistoryMapping is null
                    ? null
                    : SurveyJson.Serialize(assetHistoryMapping),
                Now = DbTime.UtcNowTruncated(),
                PublishedBy = publishedBy,
            },
            cancellationToken: cancellationToken)).ConfigureAwait(false);

        await connection.ExecuteAsync(Sql(
            "UPDATE [Surveys] SET [PublishedVersion] = @Version, "
            + "[PublishedDraftRevision] = COALESCE(@PublishedDraftRevision, [DraftRevision]), "
            + "[UpdatedAt] = @Now "
            + "WHERE [SurveyId] = @SurveyId",
            new
            {
                SurveyId = surveyId,
                Version = version,
                PublishedDraftRevision = publishedDraftRevision,
                Now = DbTime.UtcNowTruncated(),
            },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    public async Task<SurveyRecord?> FindByPublicIdAsync(
        string publicId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QueryFirstOrDefaultAsync<SurveyRecord>(Sql(
            "SELECT [SurveyId], [PublicId], [Title], [PleasanterSiteId], "
            + "       [ResponseJsonColumn], [Status], [PublishedVersion], "
            + "       [AcceptFrom], [AcceptTo], [ResponseLimit], [IsTemplate], "
            + "       [SuspendedReason], [SuspendedAt], [RequireProofOfWork], [AllowDraft], "
            + "       [AllowEmbedding], [ArchivedAt] "
            + "FROM [Surveys] WHERE [PublicId] = @PublicId",
            new { PublicId = publicId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    public async Task<SurveyRecord?> FindBySurveyIdAsync(
        Guid surveyId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QueryFirstOrDefaultAsync<SurveyRecord>(Sql(
            "SELECT [SurveyId], [PublicId], [Title], [PleasanterSiteId], "
            + "       [ResponseJsonColumn], [Status], [PublishedVersion], "
            + "       [AcceptFrom], [AcceptTo], [ResponseLimit], [IsTemplate], "
            + "       [SuspendedReason], [SuspendedAt], [RequireProofOfWork], [AllowDraft], "
            + "       [AllowEmbedding], [ArchivedAt] "
            + "FROM [Surveys] WHERE [SurveyId] = @SurveyId",
            new { SurveyId = surveyId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    public async Task<bool> SuspendForResponseLimitAsync(
        Guid surveyId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        // **公開中かつアーカイブしていない行しか止めない。**
        // 既に停止中なら 0 行で終わり、手で止めた理由（Manual）を上書きしない。
        // アーカイブと回答受付が競合しても、畳んだ後の状態を書き換えない
        var affected = await connection.ExecuteAsync(Sql(
            "UPDATE [Surveys] SET "
            + "  [Status] = @SuspendedStatus, "
            + "  [SuspendedReason] = @Reason, "
            + "  [SuspendedAt] = @Now, "
            + "  [UpdatedAt] = @Now "
            + "WHERE [SurveyId] = @SurveyId "
            + "  AND [Status] = @PublishedStatus AND [ArchivedAt] IS NULL",
            new
            {
                SurveyId = surveyId,
                SuspendedStatus = (int)SurveyStatus.Suspended,
                PublishedStatus = (int)SurveyStatus.Published,
                Reason = (int)SurveySuspendedReason.ResponseLimitReached,
                Now = DbTime.UtcNowTruncated(),
            },
            cancellationToken: cancellationToken)).ConfigureAwait(false);

        return affected > 0;
    }

    public async Task<PleasanterSiteUpdateResult> UpdatePleasanterSiteIdAsync(
        Guid surveyId,
        long pleasanterSiteId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        var destination = await connection.QueryFirstOrDefaultAsync<SiteDestinationRow>(Sql(
            "SELECT [Status], [PleasanterSiteId] FROM [Surveys] WHERE [SurveyId] = @SurveyId",
            new { SurveyId = surveyId },
            transaction,
            cancellationToken)).ConfigureAwait(false);
        if (destination is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return PleasanterSiteUpdateResult.NotFound;
        }

        if (destination.Status is not ((int)SurveyStatus.Draft)
            and not ((int)SurveyStatus.TestPublished))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return PleasanterSiteUpdateResult.NotEditable;
        }

        if (destination.PleasanterSiteId == pleasanterSiteId)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return PleasanterSiteUpdateResult.Updated;
        }

        // ⚠️ **本番の回答が 1 件でもあれば変えさせない**（Issue #542）。
        // 本公開から下書きへ戻せるようになったので、本公開前だけという前提は崩れた。
        // 回答の対応表（`ResponseTokens`）は旧サイトのレコードを指したままになり、
        // 次の編集が新サイトの別のレコードを更新しに行く。**テスト回答は捨てられるので数えない**
        var realResponses = await connection.ExecuteScalarAsync<int>(Sql(
            "SELECT COUNT(*) FROM [ResponseTokens] WHERE [SurveyId] = @SurveyId AND [IsTest] = @IsTest",
            new { SurveyId = surveyId, IsTest = false },
            transaction,
            cancellationToken)).ConfigureAwait(false);
        if (realResponses > 0)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return PleasanterSiteUpdateResult.NotEditable;
        }

        // **数えるのは送信待ちだけ**（`Pending` と `Sending`）。どちらのサイトへ行くかが
        // 決まらないため止める。
        // ⚠️ **デッドレターは数えない。** テスト公開は割り当ての誤りを見つけるためのもので、
        // **デッドレターが出るのはむしろ想定どおり。** これで止めると、
        // 直すためにサイトを変えたいときに永久に変えられなくなる
        var pending = await connection.ExecuteScalarAsync<int>(Sql(
            "SELECT COUNT(*) FROM [Responses] "
            + "WHERE [SurveyId] = @SurveyId AND [Status] <> @DeadLetterStatus",
            new { SurveyId = surveyId, DeadLetterStatus = (int)ResponseStatus.DeadLetter },
            transaction,
            cancellationToken)).ConfigureAwait(false);
        if (pending > 0)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return PleasanterSiteUpdateResult.PendingResponses;
        }

        // **旧サイトを指しているものを捨てる。** 対応表を残すと、
        // 次の回答が旧サイトのレコードを更新しに行く
        await connection.ExecuteAsync(Sql(
            "DELETE FROM [ResponseTokens] WHERE [SurveyId] = @SurveyId AND [IsTest] = @IsTest",
            new { SurveyId = surveyId, IsTest = true },
            transaction,
            cancellationToken)).ConfigureAwait(false);

        // **テストのデッドレターも捨てる。** 中身は旧サイト向けの割り当てで、
        // 再送しても確かめたいことの答えにならない。
        // ⚠️ **本番のデッドレターは消さない**（ここへ来るのは本公開前だけだが、
        // 条件を緩めたときに巻き添えにしないため明示する）
        await connection.ExecuteAsync(Sql(
            "DELETE FROM [Responses] "
            + "WHERE [SurveyId] = @SurveyId AND [IsTest] = @IsTest "
            + "  AND [Status] = @DeadLetterStatus",
            new
            {
                SurveyId = surveyId,
                IsTest = true,
                DeadLetterStatus = (int)ResponseStatus.DeadLetter,
            },
            transaction,
            cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(Sql(
            "UPDATE [Surveys] SET [PleasanterSiteId] = @PleasanterSiteId, [UpdatedAt] = @Now "
            + "WHERE [SurveyId] = @SurveyId",
            new
            {
                SurveyId = surveyId,
                PleasanterSiteId = pleasanterSiteId,
                Now = DbTime.UtcNowTruncated(),
            },
            transaction,
            cancellationToken)).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return PleasanterSiteUpdateResult.Updated;
    }

    private DatabaseProvider Provider => connectionFactory.Provider;

    /// <summary>SQL を組み立てる。**識別子は角括弧で囲む。**</summary>
    /// <remarks>
    /// **生の文字列連結をしない**ための口（<c>SqlDialect.Format</c>）。
    /// 角括弧の中だけが RDBMS ごとの引用符へ書き換わる。
    /// </remarks>
    private CommandDefinition Sql(
        string sql,
        object? parameters = null,
        DbTransaction? transaction = null,
        CancellationToken cancellationToken = default) =>
        new(SqlDialect.Format(Provider, sql), parameters, transaction, cancellationToken: cancellationToken);

    private async Task<DbConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }
}
