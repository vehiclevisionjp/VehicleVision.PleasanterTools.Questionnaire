using System.Collections.Immutable;
using VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;
using VehicleVision.PleasanterTools.Questionnaire.Core.Validation;

namespace VehicleVision.PleasanterTools.Questionnaire.Core.Tests.Validation;

/// <summary>自動返信の設定（Issue #189）。**公開の前に止める。**</summary>
public class AutoReplyValidatorTests
{
    private static Question Email(string questionId = "mail") => new()
    {
        QuestionId = questionId,
        Type = QuestionType.Text,
        Title = LocalizedText.Japanese("メールアドレス"),
        Settings = new QuestionSettings { Format = TextFormat.Email },
    };

    private static Question FreeText(string questionId = "free") => new()
    {
        QuestionId = questionId,
        Type = QuestionType.Text,
        Title = LocalizedText.Japanese("ご意見"),
    };

    private static SurveyDefinition Definition(
        AutoReplySettings? autoReply, params Question[] questions) => new()
    {
        SurveyId = "s1",
        Version = 1,
        Title = LocalizedText.Japanese("検証用"),
        Pages = [new Page { PageId = "p1", Questions = [.. questions] }],
        AutoReply = autoReply,
    };

    private static AutoReplySettings Valid => new()
    {
        Enabled = true,
        ToQuestionId = "mail",
        Subject = LocalizedText.Japanese("ご回答ありがとうございました"),
        Body = LocalizedText.Japanese("受け付けました。"),
    };

    private static AutoReplyProblemCode[] Codes(ImmutableArray<AutoReplyProblem> problems) =>
        [.. problems.Select(problem => problem.Code)];

    [Theory]
    [InlineData("online", "ご案内", true)]
    [InlineData("missing", "ご案内", false)]
    [InlineData("online", " ", false)]
    [InlineData("other", "ご案内", false)]
    public void 条件付き追記の選択肢と本文を検証する(string value, string text, bool valid)
    {
        var singleChoice = FreeText("attendance") with
        {
            Type = QuestionType.Radio,
            Choices =
            [
                new Choice("online", LocalizedText.Japanese("オンライン")),
                new Choice("other", LocalizedText.Japanese("その他"), IsOther: true),
            ],
        };
        var settings = Valid with
        {
            ConditionalBody = new("attendance", value, LocalizedText.Japanese(text)),
        };

        var codes = Codes(AutoReplyValidator.Validate(Definition(settings, Email(), singleChoice)));

        Assert.Equal(valid ? [] : [AutoReplyProblemCode.ConditionalBodyInvalid], codes);
    }

    [Fact]
    public void 設定していなければ何も言わない()
    {
        Assert.Empty(AutoReplyValidator.Validate(Definition(null, Email())));
    }

    [Fact]
    public void 無効なら中身を見ない()
    {
        // **使わない設定の不備で公開を止めない**
        var settings = new AutoReplySettings { Enabled = false };

        Assert.Empty(AutoReplyValidator.Validate(Definition(settings, Email())));
    }

    [Fact]
    public void 揃っていれば通る()
    {
        Assert.Empty(AutoReplyValidator.Validate(Definition(Valid, Email())));
    }

    [Fact]
    public void 宛先の設問が未指定なら止める()
    {
        var settings = Valid with { ToQuestionId = null };

        Assert.Equal(
            [AutoReplyProblemCode.ToQuestionMissing],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email()))));
    }

    [Fact]
    public void 消した設問を指していたら止める()
    {
        // **設問を消したあと、指しっぱなしになる**
        Assert.Equal(
            [AutoReplyProblemCode.ToQuestionNotFound],
            Codes(AutoReplyValidator.Validate(Definition(Valid, FreeText()))));
    }

    [Fact]
    public void メール形式でない設問は宛先にできない()
    {
        // **何を書いても通る欄を宛先にすると、送信は必ず失敗してデッドレターが溜まる**
        var settings = Valid with { ToQuestionId = "free" };

        Assert.Equal(
            [AutoReplyProblemCode.ToQuestionNotEmail],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email(), FreeText()))));
    }

    [Fact]
    public void 件名が空なら止める()
    {
        var settings = Valid with { Subject = LocalizedText.Japanese("   ") };

        Assert.Equal(
            [AutoReplyProblemCode.SubjectMissing],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email()))));
    }

    [Fact]
    public void 本文が空なら止める()
    {
        var settings = Valid with { Body = null };

        Assert.Equal(
            [AutoReplyProblemCode.BodyMissing],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email()))));
    }

    [Fact]
    public void 英語だけ書いてあっても不備にしない()
    {
        // **翻訳漏れであって不備ではない**（既定の言語へ落ちる）
        var settings = Valid with
        {
            Subject = new LocalizedText(new Dictionary<string, string> { ["en"] = "Thank you" }),
            Body = new LocalizedText(new Dictionary<string, string> { ["en"] = "Received." }),
        };

        Assert.Empty(AutoReplyValidator.Validate(Definition(settings, Email())));
    }

    [Fact]
    public void 差出人の表示名のどの言語にも改行を許さない()
    {
        var settings = Valid with
        {
            FromName = new LocalizedText(new Dictionary<string, string>
            {
                ["ja"] = "事務局",
                ["en"] = "Desk\r\nBcc: injected@example.test",
            }),
        };

        Assert.Equal(
            [AutoReplyProblemCode.FromNameInvalid],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email()))));
    }

    [Theory]
    [InlineData("not-an-address", AutoReplyProblemCode.ReplyToInvalid)]
    [InlineData("reply@example.test\r\nBcc: injected@example.test", AutoReplyProblemCode.ReplyToInvalid)]
    [InlineData("not-an-address", AutoReplyProblemCode.BccInvalid)]
    [InlineData("bcc@example.test\r\nTo: injected@example.test", AutoReplyProblemCode.BccInvalid)]
    public void 返信先とBCCはメールアドレスとして読めて改行が無い値だけ通す(
        string address,
        AutoReplyProblemCode expected)
    {
        var settings = expected is AutoReplyProblemCode.ReplyToInvalid
            ? Valid with { ReplyToAddress = address }
            : Valid with { BccAddress = address };

        Assert.Equal(
            [expected],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email()))));
    }

    [Fact]
    public void 返信先とBCCが未設定なら通る()
    {
        var settings = Valid with { ReplyToAddress = " ", BccAddress = null };

        Assert.Empty(AutoReplyValidator.Validate(Definition(settings, Email())));
    }

    [Fact]
    public void 不備は溜めて返す()
    {
        // **1 つ直しては公開し直す、を繰り返させない**
        var settings = new AutoReplySettings { Enabled = true };

        Assert.Equal(
            [
                AutoReplyProblemCode.ToQuestionMissing,
                AutoReplyProblemCode.SubjectMissing,
                AutoReplyProblemCode.BodyMissing,
            ],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email()))));
    }

    [Fact]
    public void 編集を許していなければ再編集リンクを止める()
    {
        // **開いても直せないリンクを送らない**（Issue #202）
        var definition = new SurveyDefinition
        {
            SurveyId = "s1",
            Version = 1,
            Title = LocalizedText.Japanese("検証用"),
            Pages = [new Page { PageId = "p1", Questions = [Email()] }],
            AllowEditingAfterSubmit = false,
            AutoReply = Valid with { Body = LocalizedText.Japanese("{{editUrl}}") },
        };

        Assert.Equal(
            [AutoReplyProblemCode.EditLinkKeywordUnavailable],
            Codes(AutoReplyValidator.Validate(definition)));
    }

    [Fact]
    public void 編集を許していれば再編集リンクは通る()
    {
        var settings = Valid with { Body = LocalizedText.Japanese("{{editUrl}}") };

        Assert.Empty(AutoReplyValidator.Validate(Definition(settings, Email())));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(366)]
    public void 範囲外の有効日数は止める(int days)
    {
        // **永久に生きるリンクを作らせない**
        var settings = Valid with
        {
            Body = LocalizedText.Japanese("{{editUrlExpiresAt}}"),
            EditLinkDays = days,
        };

        Assert.Equal(
            [AutoReplyProblemCode.EditLinkDaysInvalid],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email()))));
    }

    [Fact]
    public void リンクを付けないなら有効日数は見ない()
    {
        var settings = Valid with { EditLinkDays = 0 };

        Assert.Empty(AutoReplyValidator.Validate(Definition(settings, Email())));
    }

    [Fact]
    public void 配布物が無ければ配布リンクを止める()
    {
        var settings = Valid with { Body = LocalizedText.Japanese("{{assetsUrl}}") };

        Assert.Equal(
            [AutoReplyProblemCode.AssetsUrlKeywordUnavailable],
            Codes(AutoReplyValidator.Validate(Definition(settings, Email()))));
    }

    [Fact]
    public void 完了時だけ配る設定では配布リンクを止める()
    {
        var definition = Definition(
            Valid with { Body = LocalizedText.Japanese("{{assetsUrlExpiresAt}}") },
            Email()) with
        {
            ConfirmationMessage = LocalizedText.Japanese(
                "[資料](asset:11111111-1111-1111-1111-111111111111)"),
            AssetDelivery = new AssetDeliverySettings
            {
                Expiration = AssetTicketExpiration.CompletedOnly,
            },
        };

        Assert.Equal(
            [AutoReplyProblemCode.AssetsUrlKeywordUnavailable],
            Codes(AutoReplyValidator.Validate(definition)));
    }

    [Fact]
    public void メールで配れる配布物があれば配布リンクは通る()
    {
        var definition = Definition(
            Valid with { Body = LocalizedText.Japanese("{{assetsUrl}}") },
            Email()) with
        {
            ConfirmationMessage = LocalizedText.Japanese(
                "[資料](asset:11111111-1111-1111-1111-111111111111)"),
        };

        Assert.Empty(AutoReplyValidator.Validate(definition));
    }

    [Fact]
    public void 不備の補足に宛先そのものを入れない()
    {
        // ⚠️ **補足は画面に出る。** 設問の識別子までにとどめる
        var problems = AutoReplyValidator.Validate(Definition(Valid, FreeText()));

        Assert.Equal("mail", problems.Single().Detail);
    }
}
