using VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;
using VehicleVision.PleasanterTools.Questionnaire.Core.Mapping;
using VehicleVision.PleasanterTools.Questionnaire.Data;

namespace VehicleVision.PleasanterTools.Questionnaire.Integration.Tests;

/// <summary>公開した版を 4 RDBMS へ保存して読み戻せることを確かめる。</summary>
/// <remarks>
/// **環境変数 <c>QUESTIONNAIRE_INTEGRATION</c> を <c>1</c> にしたときだけ実行する。**
/// </remarks>
public class SurveySnapshotStoreTests
{
    private static bool Enabled =>
        Environment.GetEnvironmentVariable("QUESTIONNAIRE_INTEGRATION") == "1";

    public static TheoryData<DatabaseProvider, string> Providers() =>
        DatabaseMigrationTests.Providers();

    private static SurveyDefinition Definition(int version) => new()
    {
        SurveyId = "s1",
        Version = version,
        Title = LocalizedText.Japanese("顧客満足度アンケート🙏"),
        Pages =
        [
            new Page
            {
                PageId = "p1",
                Questions =
                [
                    new Question
                    {
                        QuestionId = "q1",
                        Type = QuestionType.Radio,
                        Title = LocalizedText.Japanese("ご満足いただけましたか"),
                        IsRequired = true,
                        Choices = [new Choice("5", LocalizedText.Japanese("とても満足"))],
                    },
                ],
            },
        ],
    };

    private static MappingDefinition Mapping() => new()
    {
        Assignments =
        [
            ColumnAssignment.Converted(
                "NumA",
                MappingConverter.Of(ConverterOperations.Map, ("map.5", "5")),
                new MappingSource("q1")),
        ],
    };

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task 公開した版を読み戻せる(DatabaseProvider provider, string connectionString)
    {
        if (!Enabled)
        {
            return;
        }

        QuestionnaireDatabase.Instance.Migrator.MigrateUp(provider, connectionString);
        var factory = new DbConnectionFactory(provider, connectionString);
        var repository = new SurveyRepository(factory);
        var snapshots = new SurveySnapshotStore(factory);

        var surveyId = Guid.NewGuid();
        var publicId = $"pub-{Guid.NewGuid():N}";

        await repository.SaveAsync(new SurveyRecord(
            surveyId, publicId, "顧客満足度アンケート", 12345, "DescriptionA", 0, null));

        await repository.PublishAsync(surveyId, 1, Definition(1), Mapping(), null);

        var snapshot = await snapshots.FindAsync(surveyId, 1);

        Assert.NotNull(snapshot);
        Assert.Equal(12345, snapshot.PleasanterSiteId);
        Assert.Equal("DescriptionA", snapshot.ResponseJsonColumn);
        // **絵文字を含む多言語の文字列が壊れずに往復すること**
        Assert.Equal("顧客満足度アンケート🙏", snapshot.Definition.Title.Get("ja"));
        Assert.Equal(QuestionType.Radio, snapshot.Definition.FindQuestion("q1")!.Type);
        Assert.Equal("NumA", snapshot.Mapping.Assignments.Single().TargetColumn);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task UTCの印が付いた時刻もそのまま保存する(
        DatabaseProvider provider,
        string connectionString)
    {
        if (!Enabled)
        {
            return;
        }

        // **管理画面の受付期間は DateTimeOffset.UtcDateTime（種別が Utc）で届く**（Issue #1152）。
        // Npgsql はこれを timestamptz として送り、時間帯を持たない列へは
        // セッションの時間帯へ変換して入れる。サーバが Asia/Tokyo だと 9 時間ずれていた。
        // 検証用の PostgreSQL は Asia/Tokyo なので、ここで捕まえられる（DbTimeTests）
        QuestionnaireDatabase.Instance.Migrator.MigrateUp(provider, connectionString);
        var repository = new SurveyRepository(new DbConnectionFactory(provider, connectionString));

        var acceptFrom = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);
        var acceptTo = new DateTime(2026, 12, 31, 14, 59, 0, DateTimeKind.Utc);
        var suspendedAt = new DateTime(2026, 12, 2, 3, 4, 5, DateTimeKind.Utc);
        var archivedAt = new DateTime(2026, 12, 3, 4, 5, 6, DateTimeKind.Utc);
        var surveyId = Guid.NewGuid();
        var record = new SurveyRecord(
            surveyId,
            $"pub-{Guid.NewGuid():N}",
            "受付期間の検証",
            1,
            null,
            (int)SurveyStatus.Published,
            1,
            AcceptFrom: acceptFrom,
            AcceptTo: acceptTo,
            SuspendedAt: suspendedAt,
            ArchivedAt: archivedAt);

        // **INSERT と UPDATE の両方を通す。** 1 回目は行が無いので INSERT、2 回目は UPDATE
        foreach (var _ in new[] { "insert", "update" })
        {
            await repository.SaveAsync(record);

            var stored = await repository.FindBySurveyIdAsync(surveyId);

            Assert.NotNull(stored);
            Assert.Equal(acceptFrom.Ticks, stored.AcceptFrom?.Ticks);
            Assert.Equal(acceptTo.Ticks, stored.AcceptTo?.Ticks);
            Assert.Equal(suspendedAt.Ticks, stored.SuspendedAt?.Ticks);
            Assert.Equal(archivedAt.Ticks, stored.ArchivedAt?.Ticks);
        }
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task 同じ版を上書きしようとすると拒否する(
        DatabaseProvider provider,
        string connectionString)
    {
        if (!Enabled)
        {
            return;
        }

        QuestionnaireDatabase.Instance.Migrator.MigrateUp(provider, connectionString);
        var factory = new DbConnectionFactory(provider, connectionString);
        var repository = new SurveyRepository(factory);

        var surveyId = Guid.NewGuid();
        await repository.SaveAsync(new SurveyRecord(
            surveyId, $"pub-{Guid.NewGuid():N}", "検証用", 1, null, 0, null));
        await repository.PublishAsync(surveyId, 1, Definition(1), Mapping(), null);

        // **版は不変。** 過去の回答を解釈するために要る
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.PublishAsync(surveyId, 1, Definition(1), Mapping(), null));
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task 公開済みの版は後の版の落とし先変更で変わらない(
        DatabaseProvider provider,
        string connectionString)
    {
        if (!Enabled)
        {
            return;
        }

        QuestionnaireDatabase.Instance.Migrator.MigrateUp(provider, connectionString);
        var factory = new DbConnectionFactory(provider, connectionString);
        var repository = new SurveyRepository(factory);
        var snapshots = new SurveySnapshotStore(factory);
        var surveyId = Guid.NewGuid();

        await repository.SaveAsync(new SurveyRecord(
            surveyId, $"pub-{Guid.NewGuid():N}", "検証用", 1, null, 0, null));
        await repository.PublishAsync(
            surveyId, 1, Definition(1) with { FallbackLanguage = "en" }, Mapping(), null);
        await repository.PublishAsync(
            surveyId, 2, Definition(2) with { FallbackLanguage = "ja" }, Mapping(), null);

        Assert.Equal("en", (await snapshots.FindAsync(surveyId, 1))!.Definition.FallbackLanguage);
        Assert.Equal("ja", (await snapshots.FindAsync(surveyId, 2))!.Definition.FallbackLanguage);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task 公開用IDからアンケートを引ける(
        DatabaseProvider provider,
        string connectionString)
    {
        if (!Enabled)
        {
            return;
        }

        QuestionnaireDatabase.Instance.Migrator.MigrateUp(provider, connectionString);
        var repository = new SurveyRepository(new DbConnectionFactory(provider, connectionString));

        var surveyId = Guid.NewGuid();
        var publicId = $"pub-{Guid.NewGuid():N}";
        await repository.SaveAsync(new SurveyRecord(
            surveyId, publicId, "検証用", 99, null, 1, 3));

        var found = await repository.FindByPublicIdAsync(publicId);

        Assert.NotNull(found);
        Assert.Equal(surveyId, found.SurveyId);
        Assert.Equal(99, found.PleasanterSiteId);
        Assert.Equal(3, found.PublishedVersion);
        Assert.Null(found.ResponseJsonColumn);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task 存在しない版はnullを返す(DatabaseProvider provider, string connectionString)
    {
        if (!Enabled)
        {
            return;
        }

        QuestionnaireDatabase.Instance.Migrator.MigrateUp(provider, connectionString);
        var snapshots = new SurveySnapshotStore(new DbConnectionFactory(provider, connectionString));

        Assert.Null(await snapshots.FindAsync(Guid.NewGuid(), 1));
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task サイトID変更はテスト対応を捨て送信待ちと本公開で拒否する(
        DatabaseProvider provider,
        string connectionString)
    {
        if (!Enabled)
        {
            return;
        }

        QuestionnaireDatabase.Instance.Migrator.MigrateUp(provider, connectionString);
        var factory = new DbConnectionFactory(provider, connectionString);
        var repository = new SurveyRepository(factory);
        var tokens = new ResponseTokenStore(factory);
        var outbox = new ResponseOutbox(factory);

        var surveyId = Guid.NewGuid();
        var token = $"tok-{Guid.NewGuid():N}";
        await repository.SaveAsync(new SurveyRecord(
            surveyId, $"pub-{Guid.NewGuid():N}", "検証用", 10, null,
            (int)SurveyStatus.TestPublished, 1));
        Assert.True(await tokens.EnsureAsync(token, surveyId, isTest: true));

        Assert.Equal(
            PleasanterSiteUpdateResult.Updated,
            await repository.UpdatePleasanterSiteIdAsync(surveyId, 20));
        Assert.Equal(20, (await repository.FindBySurveyIdAsync(surveyId))!.PleasanterSiteId);
        Assert.True(await tokens.EnsureAsync(token, surveyId, isTest: true));

        await outbox.SaveAsync(token, surveyId, 1, "{}", isTest: true);
        Assert.Equal(
            PleasanterSiteUpdateResult.PendingResponses,
            await repository.UpdatePleasanterSiteIdAsync(surveyId, 30));

        // ⚠️ **デッドレターでは止めない。** テスト公開は割り当ての誤りを見つけるためのもので、
        // デッドレターが出るのは想定どおり。ここで止めると、直すためにサイトを
        // 変えたいときに永久に変えられなくなる
        await outbox.DeadLetterAsync(token, "列へコピーできない");
        Assert.Equal(
            PleasanterSiteUpdateResult.Updated,
            await repository.UpdatePleasanterSiteIdAsync(surveyId, 25));

        // **テストのデッドレターは旧サイト向けなので、対応表と一緒に捨てる**
        Assert.Null(await outbox.FindPayloadAsync(token));

        await outbox.SaveAsync(token, surveyId, 1, "{}", isTest: true);
        await outbox.CompleteAsync(token);
        var record = await repository.FindBySurveyIdAsync(surveyId);
        await repository.SaveAsync(record! with { Status = (int)SurveyStatus.Published });
        Assert.Equal(
            PleasanterSiteUpdateResult.NotEditable,
            await repository.UpdatePleasanterSiteIdAsync(surveyId, 30));
    }
}
