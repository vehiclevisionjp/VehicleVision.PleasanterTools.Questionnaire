using System.Collections.Frozen;
using System.Globalization;
using VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;
using VehicleVision.PleasanterTools.Questionnaire.Core.Localization;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Localization;

/// <summary>サーバが画面へ返す文言。</summary>
/// <remarks>
/// <para>
/// **入れ物は <see cref="LocalizedText"/> を使い回す。**
/// ただし、画面自身の文言は未翻訳のときに <c>en</c>、<c>ja</c> の順で落とす
/// （<c>_documents/多言語対応方針.md</c> 1 章）。
/// </para>
/// <para>
/// **ここに出てくるのは管理画面向けの文言だけ。**
/// 回答画面へ返す応答は理由の符号（<c>notStarted</c> など）しか持たず、
/// 文言はブラウザの中で組み立てる。**サーバは回答者の言語を知らない**
/// （<c>_documents/多言語対応方針.md</c> 3 章）。
/// </para>
/// </remarks>
public static class ServerMessages
{
    private const string UiFallbackLanguage = "en";

    private static readonly FrozenDictionary<string, string> Korean = new Dictionary<string, string>
    {
        [ServerMessageKeys.InvalidCredentials] = "로그인 ID 또는 입력한 내용이 올바르지 않습니다.",
        [ServerMessageKeys.LoginIdAndPasswordRequired] = "로그인 ID와 비밀번호를 입력하세요.",
        [ServerMessageKeys.AdministratorAlreadyExists] = "관리자가 이미 등록되어 있습니다.",
        [ServerMessageKeys.LoginTemporarilyLocked] = "시도가 계속되어 잠시 로그인할 수 없습니다. 잠시 후 다시 시도하세요.",
        [ServerMessageKeys.EnrollmentRestartRequired] = "등록을 처음부터 다시 하세요.",
        [ServerMessageKeys.TotpAlreadyEnrolled] = "이미 2단계 인증이 등록되어 있습니다. 변경하려면 로그인한 뒤 계정 설정에서 다시 등록하세요.",
        [ServerMessageKeys.TotpCodeMismatch] = "코드가 일치하지 않습니다. 인증 앱에 표시된 번호를 확인하세요.",
        [ServerMessageKeys.TwoFactorDisabled] = "2단계 인증이 비활성화되어 있습니다. 등록하려면 관리자에게 설정 변경을 요청하세요.",
        [ServerMessageKeys.TwoFactorRequired] = "2단계 인증이 필수로 설정되어 있어 해제할 수 없습니다.",
        [ServerMessageKeys.TwoFactorNotEnrolled] = "2단계 인증이 등록되어 있지 않습니다.",
        [ServerMessageKeys.PasswordTooShort] = "비밀번호는 {0}자 이상이어야 합니다.",
        [ServerMessageKeys.PasswordSameAsLoginId] = "비밀번호에 로그인 ID와 같은 문자열을 사용할 수 없습니다.",
        [ServerMessageKeys.PasswordPolicyMismatch] = "비밀번호가 정해진 조건을 충족하지 않습니다.",
        [ServerMessageKeys.RoleNotSupported] = "역할은 Administrator / SurveyAdministrator / UserAdministrator / Editor / Auditor 중 하나를 지정하세요.",
        [ServerMessageKeys.AdminUserNotFound] = "해당 관리자를 찾을 수 없습니다.",
        [ServerMessageKeys.DuplicateLoginId] = "해당 로그인 ID는 이미 사용 중입니다.",
        [ServerMessageKeys.InvalidInput] = "입력 내용을 확인하세요.",
        [ServerMessageKeys.SelfNotAllowed] = "자신의 계정에는 실행할 수 없습니다. 다른 관리자에게 요청하세요.",
        [ServerMessageKeys.LastAdministrator] = "로그인할 수 있는 다른 관리자가 없습니다. 먼저 다른 관리자를 추가하고 로그인할 수 있는지 확인하세요.",
        [ServerMessageKeys.OperationTemporarilyLocked] = "시도가 계속되어 잠시 작업할 수 없습니다. 잠시 후 다시 시도하세요.",
        [ServerMessageKeys.InvitationInvalid] = "초대를 사용할 수 없습니다. 초대를 다시 요청하세요.",
        [ServerMessageKeys.CurrentPasswordRejected] = "현재 비밀번호가 올바르지 않습니다.",
        [ServerMessageKeys.UnsupportedLanguage] = "지원하지 않는 언어입니다.",
        [ServerMessageKeys.AdminSessionNotFound] = "해당 세션을 찾을 수 없습니다.",
        [ServerMessageKeys.CurrentSessionCannotBeRevoked] = "현재 사용 중인 세션은 여기서 종료할 수 없습니다. 대신 로그아웃하세요.",
        [ServerMessageKeys.ApiTokenFeatureDisabled] = "API 키 기능이 비활성화되어 있습니다. 사용하려면 운영자에게 설정 활성화를 요청하세요.",
        [ServerMessageKeys.ApiTokenRoleNotAllowed] = "현재 역할로는 API 키를 발급할 수 없습니다.",
        [ServerMessageKeys.ApiTokenNameInvalid] = "이름을 1~100자로 입력하세요(제어 문자는 사용할 수 없습니다).",
        [ServerMessageKeys.ApiTokenScopesInvalid] = "범위를 하나 이상 선택하세요. 부여할 수 있는 것은 surveys.read, surveys.write, surveys.publish뿐입니다.",
        [ServerMessageKeys.ApiTokenScopeExceedsRole] = "자신의 역할에 없는 권한은 범위로 부여할 수 없습니다.",
        [ServerMessageKeys.ApiTokenExpiryInvalid] = "유효 기간은 1~{0}일로 지정하세요(무기한으로 할 수 없습니다).",
        [ServerMessageKeys.ApiTokenIpAllowListInvalid] = "접속 허용 목록은 CIDR(예: 203.0.113.0/24)을 최대 {0}개까지 지정할 수 있습니다. 형식을 확인하세요.",
        [ServerMessageKeys.ApiTokenLimitReached] = "사용 중인 API 키는 1인당 최대 {0}개입니다. 불필요한 키를 먼저 폐기하세요.",
        [ServerMessageKeys.ApiTokenReloginRequired] = "SSO로 로그인한 관리자는 다시 로그인한 뒤 {0}분 이내에 발급하세요.",
        [ServerMessageKeys.ApiTokenReauthRequired] = "SSO(SAML)로 로그인한 관리자는 IdP에서 다시 인증해야 합니다. 화면의 재인증 버튼으로 다시 인증한 뒤 {0}분 이내에 발급하세요.",
        [ServerMessageKeys.ApiTokenReauthUnavailable] = "재인증을 시작할 수 없습니다. SAML이 비활성화되었거나 이 세션이 SAML로 만들어진 것이 아닙니다.",
        [ServerMessageKeys.ApiTokenNotFound] = "해당 API 키를 찾을 수 없습니다.",
        [ServerMessageKeys.ResponseNotificationMailSubject] = "설문 조사에 새 답변이 있습니다",
        [ServerMessageKeys.ResponseNotificationMailBody] = "설문 조사 \"{0}\"에 새 답변이 {1}건 도착했습니다.\n집계 기간(UTC): {2} ~ {3}\n\n답변 내용은 Pleasanter에서 확인하세요.",
        [ServerMessageKeys.RemovedSurvey] = "삭제된 설문 조사",
        [ServerMessageKeys.SurveyTitleRequired] = "제목을 입력하세요.",
        [ServerMessageKeys.PleasanterSiteIdRequired] = "Pleasanter 사이트 ID를 지정하세요.",
        [ServerMessageKeys.DefinitionAndMappingRequired] = "정의와 매핑이 모두 필요합니다.",
        [ServerMessageKeys.SurveyUpdatedByOther] = "다른 사용자가 이 설문 조사를 업데이트했습니다. 다시 불러오세요.",
        [ServerMessageKeys.QuestionImportSourceInvalid] = "가져올 설문 조사를 열 수 없습니다. 삭제, 보관 또는 변경되었는지 확인하세요.",
        [ServerMessageKeys.QuestionImportSelectionRequired] = "가져올 질문을 하나 이상 선택하세요.",
        [ServerMessageKeys.PublishBlockedByMapping] = "공개할 수 없습니다. 매핑의 문제를 수정하세요.",
        [ServerMessageKeys.PublishBlockedByFlow] = "공개할 수 없습니다. 분기의 문제를 수정하세요.",
        [ServerMessageKeys.PublishBlockedBySettings] = "공개할 수 없습니다. 일부 질문 설정에는 답변할 수 없는 지정이 있습니다.",
        [ServerMessageKeys.AutoReplyTestSubjectPrefix] = "【테스트 전송】",
        [ServerMessageKeys.AutoReplyTestLoginIdNotEmail] = "로그인 ID가 이메일 주소가 아니므로 테스트 전송을 할 수 없습니다.",
        [ServerMessageKeys.AutoReplyTestMailDisabled] = "서버에서 메일 전송을 활성화하지 않아 테스트 전송을 할 수 없습니다.",
        [ServerMessageKeys.AutoReplyTestQueueFailed] = "테스트 전송을 대기열에 등록할 수 없습니다.",
        [ServerMessageKeys.InvitationMailSubject] = "설문 조사 관리 화면 초대",
        [ServerMessageKeys.InvitationMailBody] = "설문 조사 관리 화면 초대가 도착했습니다.\n\n다음 URL을 열고 비밀번호를 정하세요.\n{0}\n\n만료: {1} (UTC)\n\n이 메일을 예상하지 못했다면 URL을 열지 말고 삭제하세요.",
        [ServerMessageKeys.PublishBlockedByAutoReply] = "공개할 수 없습니다. 자동 회신 메일 설정으로는 메일을 보낼 수 없습니다.",
        [ServerMessageKeys.PublishBlockedByLookup] = "공개할 수 없습니다. 룩업 설정에 문제가 있습니다.",
        [ServerMessageKeys.LookupCredentialInvalid] = "API 키를 입력하세요(비어 있는 값, 512자를 초과하는 값, 제어 문자는 사용할 수 없습니다).",
        [ServerMessageKeys.LookupSettingsForbidden] = "룩업 설정을 변경할 수 있는 사람은 설문 조사 관리자뿐입니다.",
        [ServerMessageKeys.NoAnswerableQuestion] = "답변할 수 있는 질문이 없습니다.",
        [ServerMessageKeys.NotPublishedYet] = "아직 공개되지 않았습니다.",
        [ServerMessageKeys.VersionAlreadyPublished] = "이 버전은 이미 공개되었습니다. 다시 불러온 후 다시 시도하세요.",
        [ServerMessageKeys.InvalidSurveyStatus] = "현재 상태에서는 이 작업을 수행할 수 없습니다. 다시 불러오세요.",
        [ServerMessageKeys.SurveyArchived] = "이 설문 조사는 보관되었습니다. 복원한 후 변경하세요.",
        [ServerMessageKeys.InvalidArchiveState] = "보관 상태가 이미 변경되었습니다. 다시 불러오세요.",
        [ServerMessageKeys.SurveyDeleteRequiresArchive] = "완전히 삭제할 수 있는 것은 보관된 설문 조사뿐입니다. 먼저 보관하세요.",
        [ServerMessageKeys.SurveyDeleteTitleMismatch] = "입력한 제목이 설문 조사 제목과 일치하지 않습니다.",
        [ServerMessageKeys.SurveyDeleteBlockedByPendingDelivery] = "전송 대기 또는 전송 중인 답변이나 메일이 남아 있어 완전히 삭제할 수 없습니다.",
        [ServerMessageKeys.TestResponsesCountChanged] = "테스트 답변의 건수가 화면에 표시된 것과 달라졌습니다. 아무것도 삭제하지 않았습니다. 다시 불러오세요.",
        [ServerMessageKeys.TestResponsesNotVerifiable] = "이 설문 조사에는 응답 JSON 열이 없어 삭제 대상을 확인할 수 없습니다. 아무것도 삭제하지 않았습니다.",
        [ServerMessageKeys.TestResponsesForbidden] = "Pleasanter가 삭제를 허용하지 않았습니다. API 키 사용자에게 레코드 삭제 권한이 있는지 확인하세요.",
        [ServerMessageKeys.SiteIdLockedAfterPublish] = "정식 공개한 설문 조사의 Pleasanter 사이트 ID는 변경할 수 없습니다.",
        [ServerMessageKeys.SiteIdBlockedByPendingResponses] = "전송 대기 중인 답변이 있어 Pleasanter 사이트 ID를 변경할 수 없습니다.",
        [ServerMessageKeys.DuplicateSiteIdMustDiffer] = "복제 대상에는 원본과 다른 Pleasanter 사이트 ID를 지정하세요.",
        [ServerMessageKeys.SurveyIsTemplate] = "이것은 템플릿입니다. 템플릿은 공개할 수 없습니다. 먼저 템플릿에서 설문 조사를 만드세요.",
        [ServerMessageKeys.SurveyImportInvalid] = "가져올 수 없는 파일입니다. 이 제품에서 내보낸 JSON인지, 크기와 버전을 확인하세요.",
        [ServerMessageKeys.SurveyImportBlocked] = "가져올 수 없습니다. 공개 전 검사와 같은 기준에서 문제가 발견되었습니다.",
        [ServerMessageKeys.TemplateSourceRequired] = "템플릿의 원본으로 사용할 설문 조사를 지정하세요.",
        [ServerMessageKeys.ThemeColorInvalid] = "색상은 #rrggbb 형식으로 지정하세요.",
        [ServerMessageKeys.EmbedHostNotAllowed] = "삽입 대상이 허용된 출처에 포함되어 있지 않습니다. 관리자에게 출처 추가를 요청하세요.",
        [ServerMessageKeys.HeaderImageRejected] = "이 이미지는 사용할 수 없습니다. PNG, JPEG, GIF 또는 WebP 형식의 2 MB 이하 이미지를 선택하세요.",
        [ServerMessageKeys.ContentAssetRejected] = "이 배포 자료는 사용할 수 없습니다. 허용된 형식과 용량을 확인하세요.",
        [ServerMessageKeys.ContentAssetLimitReached] = "이 설문 조사에 저장할 수 있는 배포 자료의 한도에 도달했습니다.",
        [ServerMessageKeys.AssetScannerUnavailable] = "바이러스 검사를 사용할 수 없어 배포 자료를 저장할 수 없습니다. 관리자에게 문의하세요.",
        [ServerMessageKeys.ResponseLimitMustBePositive] = "답변 수 한도는 1 이상이어야 합니다. 한도를 두지 않으려면 비워 두세요.",
        [ServerMessageKeys.AcceptPeriodInvalid] = "접수 종료 일시는 시작 일시보다 늦어야 합니다.",
        [ServerMessageKeys.ResponseLimitReached] = "답변 수가 한도에 도달했습니다({0} / {1}건). 다시 시작하려면 먼저 한도를 늘리세요.",
        [ServerMessageKeys.ResponseTokenRequired] = "되돌릴 답변을 지정하세요.",
        [ServerMessageKeys.DeadLetterNotFound] = "해당 답변을 찾을 수 없습니다. 이미 전송 대기로 되돌렸거나 전송이 완료되었을 수 있습니다.",
        [ServerMessageKeys.SettingsValuesRequired] = "설정 값을 지정하세요.",
        [ServerMessageKeys.PleasanterConnectionRequired] = "Pleasanter의 URL과 API 키를 지정하세요.",
        [ServerMessageKeys.PleasanterConnectionFailed] = "Pleasanter에 연결할 수 없습니다. URL, API 키, 연결 대상의 상태를 확인하세요.",
        [ServerMessageKeys.PleasanterConfigurationInvalid] = "Pleasanter 접속 대상(BaseUrl) 설정을 사용할 수 없습니다. https(루프백만 http 허용)로 지정하고 자격 증명·쿼리·프래그먼트는 포함하지 마세요.",
        [ServerMessageKeys.SettingsTestSendLoginIdNotEmail] = "로그인 ID가 이메일 주소가 아니므로 테스트 전송을 할 수 없습니다.",
        [ServerMessageKeys.MaintenanceMessageTooLong] = "메시지는 {0}자 이내로 입력하세요.",
        [ServerMessageKeys.SettingKeyNotManaged] = "관리 대상이 아닌 설정입니다: {0}",
        [ServerMessageKeys.SettingFixedExternally] = "설정 “{0}”은(는) 외부 설정으로 고정되어 있어 화면에서 변경할 수 없습니다.",
        [ServerMessageKeys.ProofOfWorkRangeInvalid] = "proof-of-work의 탐색 하한은 탐색 상한 이하로 지정하세요.",
        [ServerMessageKeys.LinkedSitesUnreachable] = "연결된 사이트를 가져올 수 없습니다. 대상 사이트 ID와 API 키 사용자의 권한을 확인하세요.",
        [ServerMessageKeys.SiteSettingsNotReadable] = "회답 저장 사이트의 설정을 읽을 수 없습니다. Pleasanter 1.5.10.0 이후는 사이트를 관리할 수 없는 API 키 사용자에게 사이트 설정을 반환하지 않습니다. API 키 사용자에게 이 사이트의 관리 권한을 부여하세요.",
        [ServerMessageKeys.FallbackLanguageUnsupported] = "대체 언어 코드가 지원되지 않는 언어입니다.",
        [ServerMessageKeys.PleasanterSiteWriteFailed] = "Pleasanter에서 사이트를 만들거나 업데이트할 수 없습니다. 권한과 설정을 확인하세요.",
        [ServerMessageKeys.SettingValueTooLong] = "{0}: {1}자 이내로 입력하세요.",
        [ServerMessageKeys.SettingNotBoolean] = "{0}: true 또는 false로 지정하세요.",
        [ServerMessageKeys.SettingNotInteger] = "{0}: 정수로 지정하세요.",
        [ServerMessageKeys.SettingBelowMinimum] = "{0}: {1} 이상으로 지정하세요.",
        [ServerMessageKeys.SettingAboveMaximum] = "{0}: {1} 이하로 지정하세요.",
        [ServerMessageKeys.MailFromAddressRequired] = "메일 전송을 활성화하려면 발신자 이메일 주소가 필요합니다.",
        [ServerMessageKeys.MailBaseUrlRequired] = "메일 전송을 활성화하려면 공개 URL이 필요합니다.",
        [ServerMessageKeys.SmtpHostRequired] = "SMTP를 사용하려면 SMTP 서버가 필요합니다.",
        [ServerMessageKeys.SesRegionRequired] = "Amazon SES를 사용하려면 리전이 필요합니다.",
        [ServerMessageKeys.AcsEndpointRequired] = "Azure Communication Services를 사용하려면 엔드포인트가 필요합니다.",
        [ServerMessageKeys.MailTransportInvalid] = "전송 방식은 Smtp, AmazonSes, AzureCommunicationServices 중에서 선택하세요.",
        [ServerMessageKeys.SmtpSecurityInvalid] = "SMTP 암호화는 StartTls, ImplicitTls, None 중에서 선택하세요.",
        [ServerMessageKeys.MailAddressInvalid] = "이메일 주소 형식이 올바르지 않습니다.",
        [ServerMessageKeys.HttpsUrlRequired] = "HTTPS 절대 URL을 입력하세요.",
        [ServerMessageKeys.HttpUrlRequired] = "http:// 또는 https://로 시작하는 절대 URL을 입력하세요.",
        [ServerMessageKeys.PleasanterUrlInvalid] = "Pleasanter의 URL은 http 또는 https 절대 URL로 지정하세요.",
        [ServerMessageKeys.PleasanterApiVersionInvalid] = "Pleasanter API 버전은 0보다 큰 숫자로 지정하세요.",
        [ServerMessageKeys.PleasanterTimeZoneRequired] = "Pleasanter API 키 사용자의 시간대를 지정하세요.",
        [ServerMessageKeys.PleasanterTimeZoneNotFound] = "Pleasanter API 키 사용자의 시간대를 찾을 수 없습니다.",
        [ServerMessageKeys.DefaultTimeZoneRequired] = "기본 시간대는 비워 둘 수 없습니다.",
        [ServerMessageKeys.TimeZoneIdUnresolved] = "시간대 ID를 해석할 수 없습니다: {0}",
        [ServerMessageKeys.TimeZoneIdInvalid] = "시간대 ID가 올바르지 않습니다: {0}",
        [ServerMessageKeys.AssetExtensionsEmpty] = "배포 자산의 허용 확장자는 비워 둘 수 없습니다.",
        [ServerMessageKeys.AssetExtensionNotAllowed] = "배포 자산에 허용할 수 없는 확장자입니다: {0}",
        [ServerMessageKeys.AttachmentExtensionsEmpty] = "답변 첨부의 허용 확장자는 비워 둘 수 없습니다.",
        [ServerMessageKeys.ColorSchemeInvalid] = "답변 화면의 고정 색 구성은 System, Light, Dark 중 하나로 지정하세요.",
        [ServerMessageKeys.EmbedHostsInvalid] = "삽입 대상은 www.example.net 또는 *.example.net 형식으로 쉼표로 구분하여 지정하세요.",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, LocalizedText> Catalog = Build();

    /// <summary>カタログに載っている鍵。**テストから照合するために公開している。**</summary>
    public static IReadOnlyCollection<string> Keys => Catalog.Keys;

    /// <summary>指定した言語の文言を返す。</summary>
    /// <remarks>
    /// **知らない鍵でも落とさない。** 鍵そのものを返す。
    /// 鍵とカタログの食い違いは単体テストで先に落ちるので、
    /// ここで例外を投げても直る場所が増えるだけ。
    /// </remarks>
    public static string Get(string key, string? language)
    {
        if (!Catalog.TryGetValue(key, out var text))
        {
            return key;
        }

        var requested = SupportedLanguages.Normalize(language);
        if (text.TryGet(requested, out var translated) && !string.IsNullOrEmpty(translated))
        {
            return translated;
        }

        if (text.TryGet(UiFallbackLanguage, out var english) && !string.IsNullOrEmpty(english))
        {
            return english;
        }

        return text.Get(LocalizedText.DefaultLanguage);
    }

    /// <summary>差し込みのある文言を返す。</summary>
    /// <remarks>
    /// **書式は言語に依存させない**（<see cref="CultureInfo.InvariantCulture"/>）。
    /// ここで差し込むのは設定値の数字であって、読み手向けに整形する数量ではない。
    /// </remarks>
    public static string Get(string key, string? language, params object[] arguments) =>
        string.Format(CultureInfo.InvariantCulture, Get(key, language), arguments);

    private static FrozenDictionary<string, LocalizedText> Build()
    {
        var catalog = new Dictionary<string, LocalizedText>(StringComparer.Ordinal);
        var zh = new Dictionary<string, string>
        {
            [ServerMessageKeys.InvalidCredentials] = "登录 ID 或输入内容不正确。",
            [ServerMessageKeys.LoginIdAndPasswordRequired] = "请输入登录 ID 和密码。",
            [ServerMessageKeys.AdministratorAlreadyExists] = "管理员已注册。",
            [ServerMessageKeys.LoginTemporarilyLocked] = "尝试次数过多，暂时无法登录。请稍后再试。",
            [ServerMessageKeys.EnrollmentRestartRequired] = "请重新开始注册。",
            [ServerMessageKeys.TotpAlreadyEnrolled] = "已注册两步验证。如需更改，请先登录，再到账户设置中重新注册。",
            [ServerMessageKeys.TotpCodeMismatch] = "代码不匹配。请确认身份验证器应用显示的号码。",
            [ServerMessageKeys.TwoFactorDisabled] = "双重身份验证已被禁用。若要注册，请请求管理员更改设置。",
            [ServerMessageKeys.TwoFactorRequired] = "双重身份验证为必需设置，因此无法解除。",
            [ServerMessageKeys.TwoFactorNotEnrolled] = "尚未注册双重身份验证。",
            [ServerMessageKeys.PasswordTooShort] = "密码至少需要 {0} 个字符。",
            [ServerMessageKeys.PasswordSameAsLoginId] = "密码不能与登录 ID 相同。",
            [ServerMessageKeys.PasswordPolicyMismatch] = "密码不符合规定的条件。",
            [ServerMessageKeys.RoleNotSupported] = "角色必须指定为 Administrator、SurveyAdministrator、UserAdministrator、Editor 或 Auditor 之一。",
            [ServerMessageKeys.AdminUserNotFound] = "未找到该管理员。",
            [ServerMessageKeys.DuplicateLoginId] = "该登录 ID 已被使用。",
            [ServerMessageKeys.InvalidInput] = "请检查输入内容。",
            [ServerMessageKeys.SelfNotAllowed] = "无法对自己的帐户执行此操作。请请求其他管理员协助。",
            [ServerMessageKeys.LastAdministrator] = "没有其他能够登录的管理员。请先添加其他管理员，并确认该管理员能够登录。",
            [ServerMessageKeys.OperationTemporarilyLocked] = "尝试次数过多，暂时无法执行此操作。请稍后再试。",
            [ServerMessageKeys.InvitationInvalid] = "该邀请无法使用。请重新发送邀请。",
            [ServerMessageKeys.CurrentPasswordRejected] = "当前密码不正确。",
            [ServerMessageKeys.UnsupportedLanguage] = "不支持该语言。",
            [ServerMessageKeys.AdminSessionNotFound] = "未找到该会话。",
            [ServerMessageKeys.CurrentSessionCannotBeRevoked] = "无法在此结束当前使用的会话。请改为注销。",
            [ServerMessageKeys.ApiTokenFeatureDisabled] = "API 密钥功能已关闭。如需使用，请请求运维人员启用该设置。",
            [ServerMessageKeys.ApiTokenRoleNotAllowed] = "当前角色无法签发 API 密钥。",
            [ServerMessageKeys.ApiTokenNameInvalid] = "请输入 1 到 100 个字符的名称（不能包含控制字符）。",
            [ServerMessageKeys.ApiTokenScopesInvalid] = "请至少选择一个范围。只能授予 surveys.read、surveys.write 和 surveys.publish。",
            [ServerMessageKeys.ApiTokenScopeExceedsRole] = "无法授予自己角色不具备的权限范围。",
            [ServerMessageKeys.ApiTokenExpiryInvalid] = "有效期请设置为 1 到 {0} 天（不能设为永久）。",
            [ServerMessageKeys.ApiTokenIpAllowListInvalid] = "允许的来源地址列表最多可指定 {0} 条 CIDR（例如 203.0.113.0/24）。请检查格式。",
            [ServerMessageKeys.ApiTokenLimitReached] = "每人最多可拥有 {0} 个有效的 API 密钥。请先吊销不再需要的密钥。",
            [ServerMessageKeys.ApiTokenReloginRequired] = "通过 SSO 登录的管理员，请重新登录后在 {0} 分钟内签发。",
            [ServerMessageKeys.ApiTokenReauthRequired] = "通过 SSO（SAML）登录的管理员需要在 IdP 重新认证。请使用页面上的重新认证按钮，并在 {0} 分钟内签发。",
            [ServerMessageKeys.ApiTokenReauthUnavailable] = "无法开始重新认证。SAML 已被禁用，或此会话不是通过 SAML 创建的。",
            [ServerMessageKeys.ApiTokenNotFound] = "未找到该 API 密钥。",
            [ServerMessageKeys.ResponseNotificationMailSubject] = "问卷有新的回答",
            [ServerMessageKeys.ResponseNotificationMailBody] = "问卷“{0}”收到了 {1} 条新回答。\n"
                + "统计期间（UTC）：{2} ～ {3}\n\n"
                + "请在 Pleasanter 中查看回答内容。",
            [ServerMessageKeys.RemovedSurvey] = "已删除的问卷",
            [ServerMessageKeys.SurveyTitleRequired] = "请输入标题。",
            [ServerMessageKeys.PleasanterSiteIdRequired] = "请指定 Pleasanter 的站点 ID。",
            [ServerMessageKeys.DefinitionAndMappingRequired] = "定义和映射均为必填项。",
            [ServerMessageKeys.SurveyUpdatedByOther] = "其他人已更新此问卷。请重新加载。",
            [ServerMessageKeys.QuestionImportSourceInvalid] = "无法打开导入来源问卷。请确认它是否已被删除、存档或更改。",
            [ServerMessageKeys.QuestionImportSelectionRequired] = "请至少选择一个要导入的问题。",
            [ServerMessageKeys.PublishBlockedByMapping] = "无法发布。请先修正映射中的问题。",
            [ServerMessageKeys.PublishBlockedByFlow] = "无法发布。请先修正分支中的问题。",
            [ServerMessageKeys.PublishBlockedBySettings] = "无法发布。某些问题的设置无法满足任何回答。",
            [ServerMessageKeys.AutoReplyTestSubjectPrefix] = "【测试发送】",
            [ServerMessageKeys.AutoReplyTestLoginIdNotEmail] = "登录 ID 不是电子邮件地址，因此无法发送测试邮件。",
            [ServerMessageKeys.AutoReplyTestMailDisabled] = "服务器端未启用邮件发送，因此无法发送测试邮件。",
            [ServerMessageKeys.AutoReplyTestQueueFailed] = "无法将测试邮件加入发送队列。",
            [ServerMessageKeys.InvitationMailSubject] = "问卷管理页面邀请",
            [ServerMessageKeys.InvitationMailBody] = "您已收到问卷管理页面的邀请。\n\n"
                + "请打开以下 URL 并设置密码。\n"
                + "{0}\n\n"
                + "到期时间：{1} (UTC)\n\n"
                + "如果您未曾预期收到此邮件，请勿打开 URL 并删除此邮件。",
            [ServerMessageKeys.PublishBlockedByAutoReply] = "无法发布。自动回复邮件的设置无法发送电子邮件。",
            [ServerMessageKeys.PublishBlockedByLookup] = "无法发布。查找设置存在问题。",
            [ServerMessageKeys.LookupCredentialInvalid] = "请输入 API 密钥（不能为空，不能超过 512 个字符，也不能包含控制字符）。",
            [ServerMessageKeys.LookupSettingsForbidden] = "只有问卷管理员才能更改查找设置。",
            [ServerMessageKeys.NoAnswerableQuestion] = "没有可回答的问题。",
            [ServerMessageKeys.NotPublishedYet] = "尚未发布。",
            [ServerMessageKeys.VersionAlreadyPublished] = "此版本已发布。请重新加载后再试。",
            [ServerMessageKeys.InvalidSurveyStatus] = "当前状态下无法执行此操作。请重新加载。",
            [ServerMessageKeys.SurveyArchived] = "此问卷已存档。请先恢复后再进行更改。",
            [ServerMessageKeys.InvalidArchiveState] = "存档状态已发生变化。请重新加载。",
            [ServerMessageKeys.SurveyDeleteRequiresArchive] = "只有已存档的问卷可以永久删除。请先存档此问卷。",
            [ServerMessageKeys.SurveyDeleteTitleMismatch] = "输入的标题与问卷标题不一致。",
            [ServerMessageKeys.SurveyDeleteBlockedByPendingDelivery] = "仍有等待发送或正在发送的回答或邮件，因此无法永久删除。",
            [ServerMessageKeys.TestResponsesCountChanged] = "测试回答的数量与画面显示的不一致，未删除任何内容。请重新加载。",
            [ServerMessageKeys.TestResponsesNotVerifiable] = "此问卷没有回答 JSON 列，无法确认删除对象，未删除任何内容。",
            [ServerMessageKeys.TestResponsesForbidden] = "Pleasanter 拒绝了删除。请确认 API 密钥的用户拥有删除记录的权限。",
            [ServerMessageKeys.SiteIdLockedAfterPublish] = "正式发布后的问卷无法更改 Pleasanter 站点 ID。",
            [ServerMessageKeys.SiteIdBlockedByPendingResponses] = "仍有等待发送的回答，因此无法更改 Pleasanter 站点 ID。",
            [ServerMessageKeys.DuplicateSiteIdMustDiffer] = "请为副本指定与原问卷不同的 Pleasanter 站点 ID。",
            [ServerMessageKeys.SurveyIsTemplate] = "这是模板。模板无法发布。请先从模板创建问卷。",
            [ServerMessageKeys.SurveyImportInvalid] = "无法导入此文件。请确认它是本产品导出的 JSON，并检查大小和版本。",
            [ServerMessageKeys.SurveyImportBlocked] = "无法导入。发现了与发布前检查相同标准的问题。",
            [ServerMessageKeys.TemplateSourceRequired] = "请指定要作为模板来源的问卷。",
            [ServerMessageKeys.ThemeColorInvalid] = "颜色请指定为 #rrggbb 格式。",
            [ServerMessageKeys.EmbedHostNotAllowed] = "嵌入目标不在允许的来源中。请请求管理员添加来源。",
            [ServerMessageKeys.HeaderImageRejected] = "无法使用此图像。请选择大小不超过 2 MB 的 PNG、JPEG、GIF 或 WebP 图像。",
            [ServerMessageKeys.ContentAssetRejected] = "无法使用此资源。请确认允许的文件类型和大小限制。",
            [ServerMessageKeys.ContentAssetLimitReached] = "此问卷已达到可保存资源的上限。",
            [ServerMessageKeys.AssetScannerUnavailable] = "由于无法使用病毒扫描，无法保存资源。请联系管理员。",
            [ServerMessageKeys.ResponseLimitMustBePositive] = "回答数上限必须至少为 1。若不设上限，请留空。",
            [ServerMessageKeys.AcceptPeriodInvalid] = "受理的结束时间必须晚于开始时间。",
            [ServerMessageKeys.ResponseLimitReached] = "回答数已达到上限（{0} / {1} 条）。请先提高上限后再继续。",
            [ServerMessageKeys.ResponseTokenRequired] = "请指定要恢复的回答。",
            [ServerMessageKeys.DeadLetterNotFound] = "未找到该回答。它可能已恢复为等待发送状态，或已发送完成。",
            [ServerMessageKeys.SettingsValuesRequired] = "请指定设置值。",
            [ServerMessageKeys.PleasanterConnectionRequired] = "请指定 Pleasanter 的 URL 和 API 密钥。",
            [ServerMessageKeys.PleasanterConnectionFailed] = "无法连接到 Pleasanter。请检查 URL、API 密钥和连接目标的状态。",
            [ServerMessageKeys.PleasanterConfigurationInvalid] = "无法使用 Pleasanter 连接目标（BaseUrl）的设置。请使用 https（仅回环地址允许 http），且不要包含凭据、查询或片段。",
            [ServerMessageKeys.SettingsTestSendLoginIdNotEmail] = "登录 ID 不是电子邮件地址，因此无法试发。",
            [ServerMessageKeys.MaintenanceMessageTooLong] = "消息请在 {0} 个字符以内输入。",
            [ServerMessageKeys.SettingKeyNotManaged] = "这不是受管理的设置：{0}",
            [ServerMessageKeys.SettingFixedExternally] = "设置“{0}”由外部配置固定，无法在界面中更改。",
            [ServerMessageKeys.ProofOfWorkRangeInvalid] = "proof-of-work 的搜索下限必须小于或等于搜索上限。",
            [ServerMessageKeys.LinkedSitesUnreachable] = "无法获取链接目标的站点。请检查对方站点 ID 以及 API 密钥所属用户的权限。",
            [ServerMessageKeys.SiteSettingsNotReadable] = "无法读取答复保存站点的设置。Pleasanter 1.5.10.0 及以后版本不会向无法管理该站点的 API 密钥用户返回站点设置。请为 API 密钥所属用户授予此站点的管理权限。",
            [ServerMessageKeys.FallbackLanguageUnsupported] = "指定的回退语言代码不是受支持的语言。",
            [ServerMessageKeys.PleasanterSiteWriteFailed] = "无法在 Pleasanter 中创建或更新站点。请检查权限和设置。",
            [ServerMessageKeys.SettingValueTooLong] = "{0}：请在 {1} 个字符以内输入。",
            [ServerMessageKeys.SettingNotBoolean] = "{0}：请指定 true 或 false。",
            [ServerMessageKeys.SettingNotInteger] = "{0}：请指定整数。",
            [ServerMessageKeys.SettingBelowMinimum] = "{0}：请指定 {1} 或更大的值。",
            [ServerMessageKeys.SettingAboveMaximum] = "{0}：请指定 {1} 或更小的值。",
            [ServerMessageKeys.MailFromAddressRequired] = "启用邮件发送需要发件人邮箱地址。",
            [ServerMessageKeys.MailBaseUrlRequired] = "启用邮件发送需要公开 URL。",
            [ServerMessageKeys.SmtpHostRequired] = "使用 SMTP 需要 SMTP 服务器。",
            [ServerMessageKeys.SesRegionRequired] = "使用 Amazon SES 需要区域。",
            [ServerMessageKeys.AcsEndpointRequired] = "使用 Azure Communication Services 需要终结点。",
            [ServerMessageKeys.MailTransportInvalid] = "发送方式请从 Smtp、AmazonSes、AzureCommunicationServices 中选择。",
            [ServerMessageKeys.SmtpSecurityInvalid] = "SMTP 加密方式请从 StartTls、ImplicitTls、None 中选择。",
            [ServerMessageKeys.MailAddressInvalid] = "电子邮件地址格式不正确。",
            [ServerMessageKeys.HttpsUrlRequired] = "请输入 HTTPS 的绝对 URL。",
            [ServerMessageKeys.HttpUrlRequired] = "请输入以 http:// 或 https:// 开头的绝对 URL。",
            [ServerMessageKeys.PleasanterUrlInvalid] = "Pleasanter 的 URL 请指定为 http 或 https 的绝对 URL。",
            [ServerMessageKeys.PleasanterApiVersionInvalid] = "Pleasanter API 版本请指定为大于 0 的数值。",
            [ServerMessageKeys.PleasanterTimeZoneRequired] = "请指定 Pleasanter API 密钥所属用户的时区。",
            [ServerMessageKeys.PleasanterTimeZoneNotFound] = "找不到 Pleasanter API 密钥所属用户的时区。",
            [ServerMessageKeys.DefaultTimeZoneRequired] = "默认时区不能为空。",
            [ServerMessageKeys.TimeZoneIdUnresolved] = "无法解析时区 ID：{0}",
            [ServerMessageKeys.TimeZoneIdInvalid] = "时区 ID 无效：{0}",
            [ServerMessageKeys.AssetExtensionsEmpty] = "分发资源的允许扩展名不能为空。",
            [ServerMessageKeys.AssetExtensionNotAllowed] = "分发资源不能允许此扩展名：{0}",
            [ServerMessageKeys.AttachmentExtensionsEmpty] = "回答附件的允许扩展名不能为空。",
            [ServerMessageKeys.ColorSchemeInvalid] = "回答页面的固定配色请指定为 System、Light、Dark 之一。",
            [ServerMessageKeys.EmbedHostsInvalid] = "嵌入来源请按 www.example.net 或 *.example.net 的形式指定，并用逗号分隔。",
        };

        var spanish = new Dictionary<string, string>
        {
            [ServerMessageKeys.InvalidCredentials] = "El ID de inicio de sesión o el valor introducido no es correcto.",
            [ServerMessageKeys.LoginIdAndPasswordRequired] = "Introduzca su ID de inicio de sesión y contraseña.",
            [ServerMessageKeys.AdministratorAlreadyExists] = "Ya se ha registrado un administrador.",
            [ServerMessageKeys.LoginTemporarilyLocked] = "Demasiados intentos. El inicio de sesión no está disponible durante un tiempo; inténtelo de nuevo más tarde.",
            [ServerMessageKeys.EnrollmentRestartRequired] = "Vuelva a iniciar el registro.",
            [ServerMessageKeys.TotpAlreadyEnrolled] = "La verificación en dos pasos ya está registrada. Para cambiarla, inicie sesión y vuelva a registrarla en la configuración de la cuenta.",
            [ServerMessageKeys.TotpCodeMismatch] = "El código no coincide. Compruebe el número mostrado en su aplicación de autenticación.",
            [ServerMessageKeys.TwoFactorDisabled] = "La autenticación de dos factores está desactivada. Pida a su administrador que cambie la configuración para registrarla.",
            [ServerMessageKeys.TwoFactorRequired] = "La autenticación de dos factores es obligatoria, por lo que no se puede eliminar.",
            [ServerMessageKeys.TwoFactorNotEnrolled] = "La autenticación de dos factores no está configurada.",
            [ServerMessageKeys.PasswordTooShort] = "Use una contraseña de al menos {0} caracteres.",
            [ServerMessageKeys.PasswordSameAsLoginId] = "La contraseña no puede ser igual al ID de inicio de sesión.",
            [ServerMessageKeys.PasswordPolicyMismatch] = "La contraseña no cumple las condiciones requeridas.",
            [ServerMessageKeys.RoleNotSupported] = "El rol debe ser Administrator, SurveyAdministrator, UserAdministrator, Editor o Auditor.",
            [ServerMessageKeys.AdminUserNotFound] = "No se encontró ese administrador.",
            [ServerMessageKeys.DuplicateLoginId] = "Ese ID de inicio de sesión ya está en uso.",
            [ServerMessageKeys.InvalidInput] = "Compruebe lo que ha introducido.",
            [ServerMessageKeys.SelfNotAllowed] = "No puede hacer esto en su propia cuenta. Pida ayuda a otro administrador.",
            [ServerMessageKeys.LastAdministrator] = "No hay ningún otro administrador que pueda iniciar sesión. Primero agregue otro administrador y confirme que puede iniciar sesión.",
            [ServerMessageKeys.OperationTemporarilyLocked] = "Demasiados intentos. Esta acción no está disponible durante un tiempo; inténtelo de nuevo más tarde.",
            [ServerMessageKeys.InvitationInvalid] = "No se puede usar esta invitación. Solicite una nueva invitación.",
            [ServerMessageKeys.CurrentPasswordRejected] = "Su contraseña actual no es correcta.",
            [ServerMessageKeys.UnsupportedLanguage] = "Ese idioma no es compatible.",
            [ServerMessageKeys.AdminSessionNotFound] = "No se encontró esa sesión.",
            [ServerMessageKeys.CurrentSessionCannotBeRevoked] = "La sesión actual no se puede cerrar desde aquí. Cierre sesión en su lugar.",
            [ServerMessageKeys.ApiTokenFeatureDisabled] = "Las claves de API están desactivadas. Pida a su operador que active la configuración primero.",
            [ServerMessageKeys.ApiTokenRoleNotAllowed] = "Su rol no puede emitir claves de API.",
            [ServerMessageKeys.ApiTokenNameInvalid] = "Escriba un nombre de 1 a 100 caracteres (no se permiten caracteres de control).",
            [ServerMessageKeys.ApiTokenScopesInvalid] = "Seleccione al menos un ámbito. Solo se pueden conceder surveys.read, surveys.write y surveys.publish.",
            [ServerMessageKeys.ApiTokenScopeExceedsRole] = "No puede conceder un ámbito que su propio rol no tiene.",
            [ServerMessageKeys.ApiTokenExpiryInvalid] = "Establezca la caducidad entre 1 y {0} días (no se pueden crear claves permanentes).",
            [ServerMessageKeys.ApiTokenIpAllowListInvalid] = "La lista de orígenes permitidos admite hasta {0} entradas CIDR (por ejemplo, 203.0.113.0/24). Compruebe el formato.",
            [ServerMessageKeys.ApiTokenLimitReached] = "Cada persona puede tener hasta {0} claves de API activas. Revoque primero una que ya no necesite.",
            [ServerMessageKeys.ApiTokenReloginRequired] = "Los administradores que iniciaron sesión con SSO deben volver a iniciar sesión y emitir la clave en un plazo de {0} minutos.",
            [ServerMessageKeys.ApiTokenReauthRequired] = "Los administradores que iniciaron sesión con SSO (SAML) deben volver a autenticarse en el IdP. Use el botón de reautenticación de la pantalla y emita la clave en un plazo de {0} minutos.",
            [ServerMessageKeys.ApiTokenReauthUnavailable] = "No se puede iniciar la reautenticación. SAML está deshabilitado o esta sesión no se creó mediante SAML.",
            [ServerMessageKeys.ApiTokenNotFound] = "No se encontró esa clave de API.",
            [ServerMessageKeys.ResponseNotificationMailSubject] = "Nuevas respuestas de encuesta",
            [ServerMessageKeys.ResponseNotificationMailBody] = "La encuesta \"{0}\" recibió {1} respuesta(s) nueva(s).\n"
                + "Período (UTC): de {2} a {3}\n\n"
                + "Consulte el contenido de las respuestas en Pleasanter.",
            [ServerMessageKeys.RemovedSurvey] = "Encuesta eliminada",
            [ServerMessageKeys.SurveyTitleRequired] = "Introduzca un título.",
            [ServerMessageKeys.PleasanterSiteIdRequired] = "Especifique el ID del sitio de Pleasanter.",
            [ServerMessageKeys.DefinitionAndMappingRequired] = "Se requieren tanto la definición como la asignación.",
            [ServerMessageKeys.SurveyUpdatedByOther] = "Otra persona actualizó esta encuesta. Vuelva a cargarla.",
            [ServerMessageKeys.QuestionImportSourceInvalid] = "No se puede abrir la encuesta de origen. Compruebe si se eliminó, archivó o modificó.",
            [ServerMessageKeys.QuestionImportSelectionRequired] = "Seleccione al menos una pregunta para importar.",
            [ServerMessageKeys.PublishBlockedByMapping] = "No se puede publicar. Primero corrija los problemas de la asignación.",
            [ServerMessageKeys.PublishBlockedByFlow] = "No se puede publicar. Primero corrija los problemas de la ramificación.",
            [ServerMessageKeys.PublishBlockedBySettings] = "No se puede publicar. Algunas preguntas tienen configuraciones que ninguna respuesta puede satisfacer.",
            [ServerMessageKeys.AutoReplyTestSubjectPrefix] = "[Prueba] ",
            [ServerMessageKeys.AutoReplyTestLoginIdNotEmail] = "No se puede enviar un mensaje de prueba porque su ID de inicio de sesión no es una dirección de correo electrónico.",
            [ServerMessageKeys.AutoReplyTestMailDisabled] = "No se puede enviar un mensaje de prueba porque el envío de correo no está habilitado en el servidor.",
            [ServerMessageKeys.AutoReplyTestQueueFailed] = "No se pudo poner en cola el mensaje de prueba.",
            [ServerMessageKeys.InvitationMailSubject] = "Ha sido invitado a la administración de cuestionarios",
            [ServerMessageKeys.InvitationMailBody] = "Ha sido invitado a la pantalla de administración de cuestionarios.\n\n"
                + "Abra la siguiente URL y elija su contraseña.\n"
                + "{0}\n\n"
                + "Caduca: {1} (UTC)\n\n"
                + "Si no esperaba este mensaje, descártelo sin abrir la URL.",
            [ServerMessageKeys.PublishBlockedByAutoReply] = "No se puede publicar. La configuración de respuesta automática no puede enviar un correo electrónico.",
            [ServerMessageKeys.PublishBlockedByLookup] = "No se puede publicar. La configuración de la búsqueda tiene problemas.",
            [ServerMessageKeys.LookupCredentialInvalid] = "Introduzca una clave de API (no se permiten valores vacíos, de más de 512 caracteres ni con caracteres de control).",
            [ServerMessageKeys.LookupSettingsForbidden] = "Solo los administradores de encuestas pueden cambiar la configuración de la búsqueda.",
            [ServerMessageKeys.NoAnswerableQuestion] = "No hay ninguna pregunta que se pueda responder.",
            [ServerMessageKeys.NotPublishedYet] = "Esta encuesta aún no se ha publicado.",
            [ServerMessageKeys.VersionAlreadyPublished] = "Esta versión ya se ha publicado. Vuelva a cargar la página e inténtelo de nuevo.",
            [ServerMessageKeys.InvalidSurveyStatus] = "Esta acción no está disponible en el estado actual. Vuelva a cargar la página.",
            [ServerMessageKeys.SurveyArchived] = "Esta encuesta está archivada. Restáurela antes de realizar cambios.",
            [ServerMessageKeys.InvalidArchiveState] = "El estado del archivo ya ha cambiado. Vuelva a cargar la página.",
            [ServerMessageKeys.SurveyDeleteRequiresArchive] = "Solo se pueden eliminar permanentemente las encuestas archivadas. Archive primero esta encuesta.",
            [ServerMessageKeys.SurveyDeleteTitleMismatch] = "El título introducido no coincide con el título de la encuesta.",
            [ServerMessageKeys.SurveyDeleteBlockedByPendingDelivery] = "Esta encuesta no se puede eliminar permanentemente mientras haya respuestas o correos pendientes o en proceso de envío.",
            [ServerMessageKeys.TestResponsesCountChanged] = "El número de respuestas de prueba ya no coincide con el mostrado. No se eliminó nada. Vuelva a cargar la página.",
            [ServerMessageKeys.TestResponsesNotVerifiable] = "Esta encuesta no tiene columna JSON de respuestas, por lo que no se puede comprobar qué eliminar. No se eliminó nada.",
            [ServerMessageKeys.TestResponsesForbidden] = "Pleasanter rechazó la eliminación. Compruebe que el usuario de la clave de API tiene permiso para eliminar registros.",
            [ServerMessageKeys.SiteIdLockedAfterPublish] = "El ID del sitio de Pleasanter no se puede cambiar después de la publicación en producción.",
            [ServerMessageKeys.SiteIdBlockedByPendingResponses] = "El ID del sitio de Pleasanter no se puede cambiar mientras haya respuestas pendientes de envío.",
            [ServerMessageKeys.DuplicateSiteIdMustDiffer] = "Especifique un ID de sitio de Pleasanter distinto del sitio donde escribe la encuesta original.",
            [ServerMessageKeys.SurveyIsTemplate] = "Esta es una plantilla. Las plantillas no se pueden publicar. Primero cree una encuesta a partir de ella.",
            [ServerMessageKeys.SurveyImportInvalid] = "No se puede importar el archivo. Compruebe que sea un JSON exportado por este producto, y su tamaño y versión.",
            [ServerMessageKeys.SurveyImportBlocked] = "No se puede importar. Se encontraron problemas con el mismo criterio que la comprobación previa a la publicación.",
            [ServerMessageKeys.TemplateSourceRequired] = "Especifique la encuesta a partir de la cual crear una plantilla.",
            [ServerMessageKeys.ThemeColorInvalid] = "Especifique los colores con el formato #rrggbb.",
            [ServerMessageKeys.EmbedHostNotAllowed] = "La URL incrustada no está en los orígenes permitidos. Pida a un administrador que agregue el origen.",
            [ServerMessageKeys.HeaderImageRejected] = "No se puede usar esa imagen. Elija una imagen PNG, JPEG, GIF o WebP de hasta 2 MB.",
            [ServerMessageKeys.ContentAssetRejected] = "No se puede usar ese recurso. Compruebe los tipos de archivo permitidos y el límite de tamaño.",
            [ServerMessageKeys.ContentAssetLimitReached] = "Esta encuesta ha alcanzado su límite de recursos.",
            [ServerMessageKeys.AssetScannerUnavailable] = "No se puede guardar el recurso porque el análisis de virus no está disponible. Póngase en contacto con un administrador.",
            [ServerMessageKeys.ResponseLimitMustBePositive] = "El límite de respuestas debe ser al menos 1. Déjelo vacío si no desea establecer un límite.",
            [ServerMessageKeys.AcceptPeriodInvalid] = "La fecha de cierre debe ser posterior a la de inicio.",
            [ServerMessageKeys.ResponseLimitReached] = "Se ha alcanzado el límite de respuestas ({0} de {1}). Aumente el límite antes de reanudar.",
            [ServerMessageKeys.ResponseTokenRequired] = "Especifique qué respuesta desea devolver.",
            [ServerMessageKeys.DeadLetterNotFound] = "No se encontró esa respuesta. Es posible que ya se haya devuelto o que se haya enviado.",
            [ServerMessageKeys.SettingsValuesRequired] = "Especifique los valores de configuración.",
            [ServerMessageKeys.PleasanterConnectionRequired] = "Especifique la URL y la clave de API de Pleasanter.",
            [ServerMessageKeys.PleasanterConnectionFailed] = "No se pudo conectar con Pleasanter. Compruebe la URL, la clave de API y el estado del destino.",
            [ServerMessageKeys.PleasanterConfigurationInvalid] = "No se puede usar la configuración del destino de conexión de Pleasanter (BaseUrl). Especifique https (http solo para loopback) sin credenciales, consulta ni fragmento.",
            [ServerMessageKeys.SettingsTestSendLoginIdNotEmail] = "El ID de inicio de sesión no es una dirección de correo, por lo que no se puede enviar una prueba.",
            [ServerMessageKeys.MaintenanceMessageTooLong] = "Introduzca un mensaje de {0} caracteres como máximo.",
            [ServerMessageKeys.SettingKeyNotManaged] = "Esta configuración no está administrada: {0}",
            [ServerMessageKeys.SettingFixedExternally] = "La configuración «{0}» está fijada por la configuración externa y no se puede cambiar desde la pantalla.",
            [ServerMessageKeys.ProofOfWorkRangeInvalid] = "El valor mínimo de búsqueda de proof-of-work no debe superar el máximo.",
            [ServerMessageKeys.LinkedSitesUnreachable] = "No se pudo obtener el sitio vinculado. Compruebe el ID del sitio de destino y los permisos del usuario de la clave de API.",
            [ServerMessageKeys.SiteSettingsNotReadable] = "No se puede leer la configuración del sitio donde se guardan las respuestas. Pleasanter 1.5.10.0 y posteriores no devuelven la configuración del sitio a un usuario de clave de API que no puede administrarlo. Conceda al usuario de la clave de API el permiso de administración de este sitio.",
            [ServerMessageKeys.FallbackLanguageUnsupported] = "El código del idioma de reserva no es un idioma admitido.",
            [ServerMessageKeys.PleasanterSiteWriteFailed] = "No se pudo crear ni actualizar el sitio en Pleasanter. Compruebe los permisos y la configuración.",
            [ServerMessageKeys.SettingValueTooLong] = "{0}: introduzca {1} caracteres como máximo.",
            [ServerMessageKeys.SettingNotBoolean] = "{0}: especifique true o false.",
            [ServerMessageKeys.SettingNotInteger] = "{0}: especifique un número entero.",
            [ServerMessageKeys.SettingBelowMinimum] = "{0}: especifique {1} o más.",
            [ServerMessageKeys.SettingAboveMaximum] = "{0}: especifique {1} o menos.",
            [ServerMessageKeys.MailFromAddressRequired] = "Se necesita una dirección de correo del remitente para habilitar el envío de correo.",
            [ServerMessageKeys.MailBaseUrlRequired] = "Se necesita una URL pública para habilitar el envío de correo.",
            [ServerMessageKeys.SmtpHostRequired] = "Se necesita un servidor SMTP para usar SMTP.",
            [ServerMessageKeys.SesRegionRequired] = "Se necesita una región para usar Amazon SES.",
            [ServerMessageKeys.AcsEndpointRequired] = "Se necesita un punto de conexión para usar Azure Communication Services.",
            [ServerMessageKeys.MailTransportInvalid] = "Elija el método de envío entre Smtp, AmazonSes o AzureCommunicationServices.",
            [ServerMessageKeys.SmtpSecurityInvalid] = "Elija el cifrado SMTP entre StartTls, ImplicitTls o None.",
            [ServerMessageKeys.MailAddressInvalid] = "El formato de la dirección de correo no es válido.",
            [ServerMessageKeys.HttpsUrlRequired] = "Introduzca una URL absoluta HTTPS.",
            [ServerMessageKeys.HttpUrlRequired] = "Introduzca una URL absoluta que empiece por http:// o https://.",
            [ServerMessageKeys.PleasanterUrlInvalid] = "Especifique la URL de Pleasanter como una URL absoluta http o https.",
            [ServerMessageKeys.PleasanterApiVersionInvalid] = "Especifique la versión de la API de Pleasanter como un número mayor que 0.",
            [ServerMessageKeys.PleasanterTimeZoneRequired] = "Especifique la zona horaria del usuario de la clave de API de Pleasanter.",
            [ServerMessageKeys.PleasanterTimeZoneNotFound] = "No se encontró la zona horaria del usuario de la clave de API de Pleasanter.",
            [ServerMessageKeys.DefaultTimeZoneRequired] = "La zona horaria predeterminada no puede estar vacía.",
            [ServerMessageKeys.TimeZoneIdUnresolved] = "No se pudo resolver el ID de zona horaria: {0}",
            [ServerMessageKeys.TimeZoneIdInvalid] = "El ID de zona horaria no es válido: {0}",
            [ServerMessageKeys.AssetExtensionsEmpty] = "Las extensiones permitidas para los recursos distribuidos no pueden estar vacías.",
            [ServerMessageKeys.AssetExtensionNotAllowed] = "Esta extensión no se puede permitir para los recursos distribuidos: {0}",
            [ServerMessageKeys.AttachmentExtensionsEmpty] = "Las extensiones permitidas para los adjuntos de respuestas no pueden estar vacías.",
            [ServerMessageKeys.ColorSchemeInvalid] = "Especifique el esquema de color fijo de la pantalla de respuestas como System, Light o Dark.",
            [ServerMessageKeys.EmbedHostsInvalid] = "Especifique los hosts de incrustación como www.example.net o *.example.net, separados por comas.",
        };

        // **言語ごとの辞書で受ける。** 3 言語目を足すときに、
        // この関数だけを直せば済むようにしておく（Issue #195）
        void AddAll(string key, IReadOnlyDictionary<string, string> byLanguage) =>
            catalog.Add(key, new LocalizedText(byLanguage));

        var german = new Dictionary<string, string>
        {
            [ServerMessageKeys.InvalidCredentials] = "Die Anmelde-ID oder der eingegebene Wert ist nicht korrekt.",
            [ServerMessageKeys.LoginIdAndPasswordRequired] = "Geben Sie Ihre Anmelde-ID und Ihr Passwort ein.",
            [ServerMessageKeys.AdministratorAlreadyExists] = "Ein Administrator wurde bereits registriert.",
            [ServerMessageKeys.LoginTemporarilyLocked] = "Zu viele Versuche. Die Anmeldung ist für eine Weile nicht verfügbar; versuchen Sie es später erneut.",
            [ServerMessageKeys.EnrollmentRestartRequired] = "Starten Sie die Registrierung erneut.",
            [ServerMessageKeys.TotpAlreadyEnrolled] = "Die Zwei-Faktor-Authentifizierung ist bereits registriert. Zum Ändern melden Sie sich an und registrieren sie in den Kontoeinstellungen neu.",
            [ServerMessageKeys.TotpCodeMismatch] = "Dieser Code stimmt nicht überein. Prüfen Sie die Nummer in Ihrer Authenticator-App.",
            [ServerMessageKeys.TwoFactorDisabled] = "Die Zwei-Faktor-Authentifizierung ist deaktiviert. Bitten Sie Ihren Administrator, die Einstellung zu ändern.",
            [ServerMessageKeys.TwoFactorRequired] = "Die Zwei-Faktor-Authentifizierung ist erforderlich und kann daher nicht entfernt werden.",
            [ServerMessageKeys.TwoFactorNotEnrolled] = "Die Zwei-Faktor-Authentifizierung ist nicht eingerichtet.",
            [ServerMessageKeys.PasswordTooShort] = "Verwenden Sie ein Passwort mit mindestens {0} Zeichen.",
            [ServerMessageKeys.PasswordSameAsLoginId] = "Das Passwort darf nicht mit der Anmelde-ID übereinstimmen.",
            [ServerMessageKeys.PasswordPolicyMismatch] = "Das Passwort erfüllt die erforderlichen Bedingungen nicht.",
            [ServerMessageKeys.RoleNotSupported] = "Die Rolle muss Administrator, SurveyAdministrator, UserAdministrator, Editor oder Auditor sein.",
            [ServerMessageKeys.AdminUserNotFound] = "Dieser Administrator wurde nicht gefunden.",
            [ServerMessageKeys.DuplicateLoginId] = "Diese Anmelde-ID wird bereits verwendet.",
            [ServerMessageKeys.InvalidInput] = "Überprüfen Sie Ihre Eingabe.",
            [ServerMessageKeys.SelfNotAllowed] = "Sie können dies nicht für Ihr eigenes Konto tun. Bitten Sie einen anderen Administrator.",
            [ServerMessageKeys.LastAdministrator] = "Kein anderer Administrator kann sich anmelden. Fügen Sie zuerst einen weiteren Administrator hinzu und bestätigen Sie dessen Anmeldung.",
            [ServerMessageKeys.OperationTemporarilyLocked] = "Zu viele Versuche. Diese Aktion ist für eine Weile nicht verfügbar; versuchen Sie es später erneut.",
            [ServerMessageKeys.InvitationInvalid] = "Diese Einladung kann nicht verwendet werden. Bitten Sie um eine neue Einladung.",
            [ServerMessageKeys.CurrentPasswordRejected] = "Ihr aktuelles Passwort ist nicht korrekt.",
            [ServerMessageKeys.UnsupportedLanguage] = "Diese Sprache wird nicht unterstützt.",
            [ServerMessageKeys.AdminSessionNotFound] = "Diese Sitzung wurde nicht gefunden.",
            [ServerMessageKeys.CurrentSessionCannotBeRevoked] = "Die aktuelle Sitzung kann hier nicht beendet werden. Melden Sie sich stattdessen ab.",
            [ServerMessageKeys.ApiTokenFeatureDisabled] = "API-Schlüssel sind deaktiviert. Bitten Sie Ihren Betreiber, die Einstellung zuerst zu aktivieren.",
            [ServerMessageKeys.ApiTokenRoleNotAllowed] = "Ihre Rolle kann keine API-Schlüssel ausstellen.",
            [ServerMessageKeys.ApiTokenNameInvalid] = "Geben Sie einen Namen mit 1 bis 100 Zeichen ein (Steuerzeichen sind nicht erlaubt).",
            [ServerMessageKeys.ApiTokenScopesInvalid] = "Wählen Sie mindestens einen Bereich. Nur surveys.read, surveys.write und surveys.publish können vergeben werden.",
            [ServerMessageKeys.ApiTokenScopeExceedsRole] = "Sie können keinen Bereich vergeben, den Ihre eigene Rolle nicht besitzt.",
            [ServerMessageKeys.ApiTokenExpiryInvalid] = "Legen Sie die Gültigkeit auf 1 bis {0} Tage fest (unbefristete Schlüssel sind nicht möglich).",
            [ServerMessageKeys.ApiTokenIpAllowListInvalid] = "Die Liste zulässiger Quelladressen nimmt bis zu {0} CIDR-Einträge an (z. B. 203.0.113.0/24). Prüfen Sie das Format.",
            [ServerMessageKeys.ApiTokenLimitReached] = "Jede Person kann bis zu {0} aktive API-Schlüssel haben. Widerrufen Sie zuerst einen nicht mehr benötigten.",
            [ServerMessageKeys.ApiTokenReloginRequired] = "Mit SSO angemeldete Administratoren müssen sich erneut anmelden und den Schlüssel innerhalb von {0} Minuten ausstellen.",
            [ServerMessageKeys.ApiTokenReauthRequired] = "Mit SSO (SAML) angemeldete Administratoren müssen sich beim IdP erneut authentifizieren. Verwenden Sie die Schaltfläche zur erneuten Authentifizierung und stellen Sie den Schlüssel innerhalb von {0} Minuten aus.",
            [ServerMessageKeys.ApiTokenReauthUnavailable] = "Die erneute Authentifizierung kann nicht gestartet werden. SAML ist deaktiviert oder diese Sitzung wurde nicht über SAML erstellt.",
            [ServerMessageKeys.ApiTokenNotFound] = "Dieser API-Schlüssel wurde nicht gefunden.",
            [ServerMessageKeys.ResponseNotificationMailSubject] = "Neue Umfrageantworten",
            [ServerMessageKeys.ResponseNotificationMailBody] = "Die Umfrage „{0}“ hat {1} neue Antwort(en) erhalten.\nZeitraum (UTC): {2} bis {3}\n\nZeigen Sie den Antwortinhalt in Pleasanter an.",
            [ServerMessageKeys.RemovedSurvey] = "Gelöschte Umfrage",
            [ServerMessageKeys.SurveyTitleRequired] = "Geben Sie einen Titel ein.",
            [ServerMessageKeys.PleasanterSiteIdRequired] = "Geben Sie die Pleasanter-Site-ID an.",
            [ServerMessageKeys.DefinitionAndMappingRequired] = "Sowohl die Definition als auch die Zuordnung sind erforderlich.",
            [ServerMessageKeys.SurveyUpdatedByOther] = "Jemand anderes hat diese Umfrage aktualisiert. Laden Sie sie neu.",
            [ServerMessageKeys.QuestionImportSourceInvalid] = "Die Quellumfrage kann nicht geöffnet werden. Prüfen Sie, ob sie gelöscht, archiviert oder geändert wurde.",
            [ServerMessageKeys.QuestionImportSelectionRequired] = "Wählen Sie mindestens eine zu importierende Frage aus.",
            [ServerMessageKeys.PublishBlockedByMapping] = "Veröffentlichung nicht möglich. Beheben Sie zuerst die Probleme in der Zuordnung.",
            [ServerMessageKeys.PublishBlockedByFlow] = "Veröffentlichung nicht möglich. Beheben Sie zuerst die Probleme in der Verzweigung.",
            [ServerMessageKeys.PublishBlockedBySettings] = "Veröffentlichung nicht möglich. Einige Fragen haben Einstellungen, die keine Antwort erfüllen kann.",
            [ServerMessageKeys.AutoReplyTestSubjectPrefix] = "[Test] ",
            [ServerMessageKeys.AutoReplyTestLoginIdNotEmail] = "Ihre Anmelde-ID ist keine E-Mail-Adresse, daher kann keine Testnachricht gesendet werden.",
            [ServerMessageKeys.AutoReplyTestMailDisabled] = "Der E-Mail-Versand ist auf dem Server nicht aktiviert, daher kann keine Testnachricht gesendet werden.",
            [ServerMessageKeys.AutoReplyTestQueueFailed] = "Die Testnachricht konnte nicht in die Warteschlange gestellt werden.",
            [ServerMessageKeys.InvitationMailSubject] = "Sie wurden zur Umfrageverwaltung eingeladen",
            [ServerMessageKeys.InvitationMailBody] = "Sie wurden zum Verwaltungsbildschirm für Umfragen eingeladen.\n\nÖffnen Sie die folgende URL und wählen Sie Ihr Passwort.\n{0}\n\nLäuft ab: {1} (UTC)\n\nWenn Sie dies nicht erwartet haben, löschen Sie diese Nachricht, ohne die URL zu öffnen.",
            [ServerMessageKeys.PublishBlockedByAutoReply] = "Veröffentlichung nicht möglich. Die Einstellungen für automatische Antworten können keine E-Mail senden.",
            [ServerMessageKeys.PublishBlockedByLookup] = "Veröffentlichung nicht möglich. Die Lookup-Einstellungen sind fehlerhaft.",
            [ServerMessageKeys.LookupCredentialInvalid] = "Geben Sie einen API-Schlüssel ein (leere Werte, mehr als 512 Zeichen und Steuerzeichen sind nicht zulässig).",
            [ServerMessageKeys.LookupSettingsForbidden] = "Nur Umfrageadministratoren können die Lookup-Einstellungen ändern.",
            [ServerMessageKeys.NoAnswerableQuestion] = "Es gibt keine Frage, die beantwortet werden kann.",
            [ServerMessageKeys.NotPublishedYet] = "Diese Umfrage wurde noch nicht veröffentlicht.",
            [ServerMessageKeys.VersionAlreadyPublished] = "Diese Version wurde bereits veröffentlicht. Laden Sie die Seite neu und versuchen Sie es erneut.",
            [ServerMessageKeys.InvalidSurveyStatus] = "Diese Aktion ist im aktuellen Zustand nicht verfügbar. Laden Sie die Seite neu.",
            [ServerMessageKeys.SurveyArchived] = "Diese Umfrage ist archiviert. Stellen Sie sie wieder her, bevor Sie Änderungen vornehmen.",
            [ServerMessageKeys.InvalidArchiveState] = "Der Archivstatus wurde bereits geändert. Laden Sie die Seite neu.",
            [ServerMessageKeys.SurveyDeleteRequiresArchive] = "Nur archivierte Umfragen können dauerhaft gelöscht werden. Archivieren Sie diese Umfrage zuerst.",
            [ServerMessageKeys.SurveyDeleteTitleMismatch] = "Der eingegebene Titel stimmt nicht mit dem Titel der Umfrage überein.",
            [ServerMessageKeys.SurveyDeleteBlockedByPendingDelivery] = "Diese Umfrage kann nicht dauerhaft gelöscht werden, solange Antworten oder E-Mails ausstehen oder gesendet werden.",
            [ServerMessageKeys.TestResponsesCountChanged] = "Die Anzahl der Testantworten stimmt nicht mehr mit der Anzeige überein. Es wurde nichts gelöscht. Laden Sie die Seite neu.",
            [ServerMessageKeys.TestResponsesNotVerifiable] = "Diese Umfrage hat keine JSON-Spalte für Antworten, daher kann das Löschziel nicht geprüft werden. Es wurde nichts gelöscht.",
            [ServerMessageKeys.TestResponsesForbidden] = "Pleasanter hat das Löschen abgelehnt. Prüfen Sie, ob der Benutzer des API-Schlüssels Datensätze löschen darf.",
            [ServerMessageKeys.SiteIdLockedAfterPublish] = "Die Pleasanter-Site-ID kann nach der Produktionsveröffentlichung nicht geändert werden.",
            [ServerMessageKeys.SiteIdBlockedByPendingResponses] = "Die Pleasanter-Site-ID kann nicht geändert werden, solange Antworten auf den Versand warten.",
            [ServerMessageKeys.DuplicateSiteIdMustDiffer] = "Geben Sie eine andere Pleasanter-Site-ID an als diejenige, in die die ursprüngliche Umfrage schreibt.",
            [ServerMessageKeys.SurveyIsTemplate] = "Dies ist eine Vorlage. Vorlagen können nicht veröffentlicht werden. Erstellen Sie zuerst eine Umfrage daraus.",
            [ServerMessageKeys.SurveyImportInvalid] = "Die Datei kann nicht importiert werden. Prüfen Sie, ob es ein von diesem Produkt exportiertes JSON ist, sowie Größe und Version.",
            [ServerMessageKeys.SurveyImportBlocked] = "Import nicht möglich. Es wurden Probleme nach demselben Maßstab wie bei der Prüfung vor der Veröffentlichung gefunden.",
            [ServerMessageKeys.TemplateSourceRequired] = "Geben Sie die Umfrage an, aus der eine Vorlage erstellt werden soll.",
            [ServerMessageKeys.ThemeColorInvalid] = "Geben Sie Farben im Format #rrggbb an.",
            [ServerMessageKeys.EmbedHostNotAllowed] = "Die eingebettete URL befindet sich nicht in den zulässigen Quellen. Bitten Sie einen Administrator, sie hinzuzufügen.",
            [ServerMessageKeys.HeaderImageRejected] = "Dieses Bild kann nicht verwendet werden. Wählen Sie ein PNG-, JPEG-, GIF- oder WebP-Bild mit höchstens 2 MB.",
            [ServerMessageKeys.ContentAssetRejected] = "Dieses Asset kann nicht verwendet werden. Prüfen Sie die zulässigen Dateitypen und die Größenbeschränkung.",
            [ServerMessageKeys.ContentAssetLimitReached] = "Diese Umfrage hat das Asset-Limit erreicht.",
            [ServerMessageKeys.AssetScannerUnavailable] = "Das Asset kann nicht gespeichert werden, da die Virenprüfung nicht verfügbar ist. Wenden Sie sich an einen Administrator.",
            [ServerMessageKeys.ResponseLimitMustBePositive] = "Die Antwortgrenze muss mindestens 1 betragen. Lassen Sie das Feld für keine Begrenzung leer.",
            [ServerMessageKeys.AcceptPeriodInvalid] = "Das Ende des Erfassungszeitraums muss nach dem Beginn liegen.",
            [ServerMessageKeys.ResponseLimitReached] = "Die Antwortgrenze wurde erreicht ({0} von {1}). Erhöhen Sie die Grenze vor der Fortsetzung.",
            [ServerMessageKeys.ResponseTokenRequired] = "Geben Sie an, welche Antwort zurückgesetzt werden soll.",
            [ServerMessageKeys.DeadLetterNotFound] = "Diese Antwort wurde nicht gefunden. Sie wurde möglicherweise bereits zurückgestellt oder bereits gesendet.",
            [ServerMessageKeys.SettingsValuesRequired] = "Geben Sie die Einstellungswerte an.",
            [ServerMessageKeys.PleasanterConnectionRequired] = "Geben Sie die Pleasanter-URL und den API-Schlüssel an.",
            [ServerMessageKeys.PleasanterConnectionFailed] = "Die Verbindung zu Pleasanter ist fehlgeschlagen. Prüfen Sie URL, API-Schlüssel und den Zustand des Ziels.",
            [ServerMessageKeys.PleasanterConfigurationInvalid] = "Die Einstellung für das Pleasanter-Verbindungsziel (BaseUrl) ist nicht verwendbar. Geben Sie https an (http nur für Loopback) – ohne Anmeldedaten, Abfrage oder Fragment.",
            [ServerMessageKeys.SettingsTestSendLoginIdNotEmail] = "Die Anmelde-ID ist keine E-Mail-Adresse, daher kann keine Testnachricht gesendet werden.",
            [ServerMessageKeys.MaintenanceMessageTooLong] = "Geben Sie eine Nachricht mit höchstens {0} Zeichen ein.",
            [ServerMessageKeys.SettingKeyNotManaged] = "Diese Einstellung wird nicht verwaltet: {0}",
            [ServerMessageKeys.SettingFixedExternally] = "Die Einstellung „{0}“ ist durch externe Konfiguration festgelegt und kann auf dem Bildschirm nicht geändert werden.",
            [ServerMessageKeys.ProofOfWorkRangeInvalid] = "Der untere Suchwert für Proof-of-Work darf den oberen nicht überschreiten.",
            [ServerMessageKeys.LinkedSitesUnreachable] = "Die verknüpfte Site konnte nicht abgerufen werden. Prüfen Sie die ID der Zielsite und die Berechtigungen des API-Schlüssel-Benutzers.",
            [ServerMessageKeys.SiteSettingsNotReadable] = "Die Einstellungen der Antwort-Site können nicht gelesen werden. Pleasanter 1.5.10.0 und neuer geben einem API-Schlüssel-Benutzer, der die Site nicht verwalten darf, keine Site-Einstellungen zurück. Erteilen Sie dem API-Schlüssel-Benutzer die Verwaltungsberechtigung für diese Site.",
            [ServerMessageKeys.FallbackLanguageUnsupported] = "Der Code der Rückfallsprache ist keine unterstützte Sprache.",
            [ServerMessageKeys.PleasanterSiteWriteFailed] = "Die Site konnte in Pleasanter nicht erstellt oder aktualisiert werden. Prüfen Sie Berechtigungen und Einstellungen.",
            [ServerMessageKeys.SettingValueTooLong] = "{0}: Geben Sie höchstens {1} Zeichen ein.",
            [ServerMessageKeys.SettingNotBoolean] = "{0}: Geben Sie true oder false an.",
            [ServerMessageKeys.SettingNotInteger] = "{0}: Geben Sie eine ganze Zahl an.",
            [ServerMessageKeys.SettingBelowMinimum] = "{0}: Geben Sie mindestens {1} an.",
            [ServerMessageKeys.SettingAboveMaximum] = "{0}: Geben Sie höchstens {1} an.",
            [ServerMessageKeys.MailFromAddressRequired] = "Zum Aktivieren des E-Mail-Versands ist eine Absenderadresse erforderlich.",
            [ServerMessageKeys.MailBaseUrlRequired] = "Zum Aktivieren des E-Mail-Versands ist eine öffentliche URL erforderlich.",
            [ServerMessageKeys.SmtpHostRequired] = "Zur Verwendung von SMTP ist ein SMTP-Server erforderlich.",
            [ServerMessageKeys.SesRegionRequired] = "Zur Verwendung von Amazon SES ist eine Region erforderlich.",
            [ServerMessageKeys.AcsEndpointRequired] = "Zur Verwendung von Azure Communication Services ist ein Endpunkt erforderlich.",
            [ServerMessageKeys.MailTransportInvalid] = "Wählen Sie die Versandart aus Smtp, AmazonSes oder AzureCommunicationServices.",
            [ServerMessageKeys.SmtpSecurityInvalid] = "Wählen Sie die SMTP-Verschlüsselung aus StartTls, ImplicitTls oder None.",
            [ServerMessageKeys.MailAddressInvalid] = "Das Format der E-Mail-Adresse ist ungültig.",
            [ServerMessageKeys.HttpsUrlRequired] = "Geben Sie eine absolute HTTPS-URL ein.",
            [ServerMessageKeys.HttpUrlRequired] = "Geben Sie eine absolute URL ein, die mit http:// oder https:// beginnt.",
            [ServerMessageKeys.PleasanterUrlInvalid] = "Geben Sie die Pleasanter-URL als absolute http- oder https-URL an.",
            [ServerMessageKeys.PleasanterApiVersionInvalid] = "Geben Sie die Pleasanter-API-Version als Zahl größer als 0 an.",
            [ServerMessageKeys.PleasanterTimeZoneRequired] = "Geben Sie die Zeitzone des Pleasanter-API-Schlüssel-Benutzers an.",
            [ServerMessageKeys.PleasanterTimeZoneNotFound] = "Die Zeitzone des Pleasanter-API-Schlüssel-Benutzers wurde nicht gefunden.",
            [ServerMessageKeys.DefaultTimeZoneRequired] = "Die Standardzeitzone darf nicht leer sein.",
            [ServerMessageKeys.TimeZoneIdUnresolved] = "Die Zeitzonen-ID konnte nicht aufgelöst werden: {0}",
            [ServerMessageKeys.TimeZoneIdInvalid] = "Die Zeitzonen-ID ist ungültig: {0}",
            [ServerMessageKeys.AssetExtensionsEmpty] = "Die erlaubten Erweiterungen für verteilte Ressourcen dürfen nicht leer sein.",
            [ServerMessageKeys.AssetExtensionNotAllowed] = "Diese Erweiterung kann für verteilte Ressourcen nicht erlaubt werden: {0}",
            [ServerMessageKeys.AttachmentExtensionsEmpty] = "Die erlaubten Erweiterungen für Antwortanhänge dürfen nicht leer sein.",
            [ServerMessageKeys.ColorSchemeInvalid] = "Geben Sie das feste Farbschema der Antwortseite als System, Light oder Dark an.",
            [ServerMessageKeys.EmbedHostsInvalid] = "Geben Sie Einbettungs-Hosts als www.example.net oder *.example.net an, durch Kommas getrennt.",
        };

        // **2 言語ぶんの書き方は残す。** 既存の Add 呼び出しを書き換えない
        // ⚠️ **3 言語目からは言語ごとの辞書で足すこと。**
        // 引数を増やしていくと、**言語が 1 つ増えるたびに Add 呼び出しのすべて**
        // （2026-09-25 時点で 67 か所）**を書き換える**ことになり、
        // 言語ごとに分けて進めている作業が必ずぶつかる。
        var byOtherLanguage = new Dictionary<string, IReadOnlyDictionary<string, string>>(
            StringComparer.Ordinal)
        {
            ["de"] = german,
            ["es"] = spanish,
            ["ko"] = Korean,
            ["zh"] = zh,
        };

        void Add(string key, string ja, string en, string? vi = null)
        {
            var byLanguage = new Dictionary<string, string>
            {
                [SupportedLanguages.Default] = ja,
                ["en"] = en,
            };

            if (vi is not null)
            {
                byLanguage.Add("vi", vi);
            }

            // **訳の無い鍵は入れない。** 入れないことで en へ落ちる
            foreach (var (language, texts) in byOtherLanguage)
            {
                if (texts.TryGetValue(key, out var text))
                {
                    byLanguage[language] = text;
                }
            }

            AddAll(key, byLanguage);
        }

        // ---- 認証 -----------------------------------------------------------
        Add(
            ServerMessageKeys.InvalidCredentials,
            "ログイン ID または入力内容が正しくありません。",
            "The sign-in ID or the value you entered is not correct.",
            "ID đăng nhập hoặc nội dung đã nhập không chính xác.");

        Add(
            ServerMessageKeys.LoginIdAndPasswordRequired,
            "ログイン ID とパスワードを入力してください。",
            "Enter your sign-in ID and password.",
            "Vui lòng nhập ID đăng nhập và mật khẩu.");

        Add(
            ServerMessageKeys.AdministratorAlreadyExists,
            "管理者はすでに登録されています。",
            "An administrator has already been registered.",
            "Quản trị viên đã được đăng ký.");

        Add(
            ServerMessageKeys.LoginTemporarilyLocked,
            "試行が続いたため、しばらくログインできません。時間を置いてお試しください。",
            "Too many attempts. Sign-in is unavailable for a while; please try again later.",
            "Do đã có quá nhiều lần thử, bạn không thể đăng nhập trong một thời gian. Vui lòng thử lại sau.");

        Add(
            ServerMessageKeys.EnrollmentRestartRequired,
            "登録をやり直してください。",
            "Start the registration over.",
            "Vui lòng thực hiện lại việc đăng ký.");

        Add(
            ServerMessageKeys.TotpAlreadyEnrolled,
            "2 要素認証はすでに登録されています。変更するには、ログインしてからアカウント設定で登録し直してください。",
            "Two-factor authentication is already set up. To change it, sign in and register again from your account settings.",
            "Xác thực hai yếu tố đã được đăng ký. Để thay đổi, hãy đăng nhập rồi đăng ký lại trong phần cài đặt tài khoản.");

        Add(
            ServerMessageKeys.TotpCodeMismatch,
            "コードが一致しません。認証アプリの表示をご確認ください。",
            "That code does not match. Check the number shown in your authenticator app.",
            "Mã không khớp. Vui lòng kiểm tra số hiển thị trong ứng dụng xác thực.");

        Add(
            ServerMessageKeys.TwoFactorDisabled,
            "2 要素認証は無効に設定されています。登録するには、管理者に設定の変更を依頼してください。",
            "Two-factor authentication is turned off. Ask your operator to change the setting first.",
            "Xác thực hai yếu tố đã bị tắt. Để đăng ký, hãy yêu cầu quản trị viên thay đổi cài đặt.");

        Add(
            ServerMessageKeys.TwoFactorRequired,
            "2 要素認証が必須に設定されているため、解除できません。",
            "Two-factor authentication is required, so it cannot be removed.",
            "Không thể hủy vì xác thực hai yếu tố là bắt buộc.");

        Add(
            ServerMessageKeys.TwoFactorNotEnrolled,
            "2 要素認証は登録されていません。",
            "Two-factor authentication is not set up.",
            "Xác thực hai yếu tố chưa được đăng ký.");

        Add(
            ServerMessageKeys.PasswordTooShort,
            "パスワードは {0} 文字以上にしてください。",
            "Use a password of at least {0} characters.",
            "Mật khẩu phải có ít nhất {0} ký tự.");

        Add(
            ServerMessageKeys.PasswordSameAsLoginId,
            "パスワードにログイン ID と同じ文字列は使えません。",
            "The password cannot be the same as the sign-in ID.",
            "Mật khẩu không thể giống với ID đăng nhập.");

        Add(
            ServerMessageKeys.PasswordPolicyMismatch,
            "パスワードが決められた条件を満たしていません。",
            "The password does not meet the required conditions.",
            "Mật khẩu không đáp ứng các điều kiện đã quy định.");

        // ---- 管理者の管理 ---------------------------------------------------
        Add(
            ServerMessageKeys.RoleNotSupported,
            "役割は Administrator / SurveyAdministrator / UserAdministrator / Editor / Auditor のいずれかを指定してください。",
            "The role must be one of Administrator, SurveyAdministrator, UserAdministrator, Editor or Auditor.",
            "Vai trò phải là một trong các giá trị Administrator, SurveyAdministrator, UserAdministrator, Editor hoặc Auditor.");

        Add(
            ServerMessageKeys.AdminUserNotFound,
            "その管理者は見つかりません。",
            "That administrator was not found.",
            "Không tìm thấy quản trị viên đó.");

        Add(
            ServerMessageKeys.DuplicateLoginId,
            "そのログイン ID はすでに使われています。",
            "That sign-in ID is already taken.",
            "ID đăng nhập đó đã được sử dụng.");

        Add(
            ServerMessageKeys.InvalidInput,
            "入力をご確認ください。",
            "Check what you entered.",
            "Vui lòng kiểm tra nội dung đã nhập.");

        Add(
            ServerMessageKeys.SelfNotAllowed,
            "自分自身に対しては実行できません。別の管理者に依頼してください。",
            "You cannot do this to your own account. Ask another administrator.",
            "Bạn không thể thực hiện thao tác này với chính mình. Vui lòng yêu cầu quản trị viên khác.");

        Add(
            ServerMessageKeys.LastAdministrator,
            "他にログインできる管理者がいません。"
            + "先に別の管理者を追加し、その管理者がログインできることを確かめてください。",
            "No other administrator can sign in. Add another administrator first "
            + "and confirm that they can sign in.",
            "Không có quản trị viên nào khác có thể đăng nhập. Hãy thêm quản trị viên khác trước và xác nhận rằng họ có thể đăng nhập.");

        Add(
            ServerMessageKeys.OperationTemporarilyLocked,
            "試行が続いたため、しばらく操作できません。時間を置いてお試しください。",
            "Too many attempts. This action is unavailable for a while; please try again later.",
            "Do đã có quá nhiều lần thử, thao tác này không thể thực hiện trong một thời gian. Vui lòng thử lại sau.");

        Add(
            ServerMessageKeys.InvitationInvalid,
            "招待が使用できません。招待をやり直してください。",
            "That invitation cannot be used. Ask for a new invitation.",
            "Không thể sử dụng lời mời này. Vui lòng yêu cầu một lời mời mới.");

        Add(
            ServerMessageKeys.CurrentPasswordRejected,
            "今のパスワードが正しくありません。",
            "Your current password is not correct.",
            "Mật khẩu hiện tại không chính xác.");

        Add(
            ServerMessageKeys.UnsupportedLanguage,
            "対応していない言語です。",
            "That language is not supported.",
            "Ngôn ngữ này không được hỗ trợ.");

        Add(
            ServerMessageKeys.AdminSessionNotFound,
            "そのセッションは見つかりません。",
            "That session was not found.",
            "Không tìm thấy phiên đó.");

        Add(
            ServerMessageKeys.CurrentSessionCannotBeRevoked,
            "現在使っているセッションはここから終了できません。ログアウトしてください。",
            "The current session cannot be ended here. Sign out instead.",
            "Không thể kết thúc phiên đang sử dụng tại đây. Vui lòng đăng xuất.");

        // ---- 管理 API の個人トークン（API キー。Issue #1025） ----------------------

        Add(
            ServerMessageKeys.ApiTokenFeatureDisabled,
            "API キーの機能は無効です。使うには、運用者が設定を有効にする必要があります。",
            "API keys are turned off. Ask your operator to enable the setting first.",
            "Tính năng khóa API đang tắt. Hãy yêu cầu người vận hành bật cài đặt trước.");

        Add(
            ServerMessageKeys.ApiTokenRoleNotAllowed,
            "この役割では API キーを発行できません。",
            "Your role cannot issue API keys.",
            "Vai trò của bạn không thể phát hành khóa API.");

        Add(
            ServerMessageKeys.ApiTokenNameInvalid,
            "名前を 1〜100 文字で入力してください（制御文字は使えません）。",
            "Enter a name of 1 to 100 characters (control characters are not allowed).",
            "Vui lòng nhập tên từ 1 đến 100 ký tự (không được dùng ký tự điều khiển).");

        Add(
            ServerMessageKeys.ApiTokenScopesInvalid,
            "スコープを 1 つ以上選んでください。付けられるのは surveys.read・surveys.write・surveys.publish だけです。",
            "Select at least one scope. Only surveys.read, surveys.write and surveys.publish can be granted.",
            "Vui lòng chọn ít nhất một phạm vi. Chỉ có thể cấp surveys.read, surveys.write và surveys.publish.");

        Add(
            ServerMessageKeys.ApiTokenScopeExceedsRole,
            "自分の役割が持たない権限は、スコープに付けられません。",
            "You cannot grant a scope that your own role does not have.",
            "Bạn không thể cấp phạm vi mà vai trò của chính bạn không có.");

        Add(
            ServerMessageKeys.ApiTokenExpiryInvalid,
            "有効期限は 1〜{0} 日で指定してください（無期限にはできません）。",
            "Set the expiry to between 1 and {0} days (keys cannot be made permanent).",
            "Vui lòng đặt thời hạn từ 1 đến {0} ngày (không thể đặt vô thời hạn).");

        Add(
            ServerMessageKeys.ApiTokenIpAllowListInvalid,
            "接続元の許可リストは、CIDR（例: 203.0.113.0/24）を最大 {0} 件まで指定できます。書き方を確認してください。",
            "The allowed source list accepts up to {0} CIDR entries (for example 203.0.113.0/24). Check the format.",
            "Danh sách nguồn kết nối được phép chấp nhận tối đa {0} mục CIDR (ví dụ 203.0.113.0/24). Vui lòng kiểm tra định dạng.");

        Add(
            ServerMessageKeys.ApiTokenLimitReached,
            "使える API キーは 1 人 {0} 本までです。不要なものを失効させてから発行してください。",
            "Each person can have up to {0} active API keys. Revoke one you no longer need first.",
            "Mỗi người có tối đa {0} khóa API đang dùng. Hãy thu hồi khóa không cần trước.");

        Add(
            ServerMessageKeys.ApiTokenReloginRequired,
            "SSO で入った管理者は、直前（{0} 分以内）にログインし直してから発行してください。",
            "Administrators who signed in with SSO must sign in again, then issue the key within {0} minutes.",
            "Quản trị viên đăng nhập bằng SSO phải đăng nhập lại, rồi phát hành khóa trong vòng {0} phút.");

        Add(
            ServerMessageKeys.ApiTokenReauthRequired,
            "SSO（SAML）で入った管理者は、IdP で再認証が必要です。画面の再認証のボタンから認証し直し、{0} 分以内に発行してください。",
            "Administrators who signed in with SSO (SAML) must re-authenticate at the IdP. Use the re-authenticate button on the page, then issue the key within {0} minutes.",
            "Quản trị viên đăng nhập bằng SSO (SAML) phải xác thực lại tại IdP. Hãy dùng nút xác thực lại trên màn hình, rồi phát hành khóa trong vòng {0} phút.");

        Add(
            ServerMessageKeys.ApiTokenReauthUnavailable,
            "再認証を始められません。SAML が無効になっているか、このセッションは SAML で入ったものではありません。",
            "Re-authentication cannot start. SAML is disabled, or this session was not created through SAML.",
            "Không thể bắt đầu xác thực lại. SAML đã bị tắt hoặc phiên này không được tạo qua SAML.");

        Add(
            ServerMessageKeys.ApiTokenNotFound,
            "その API キーは見つかりません。",
            "That API key was not found.",
            "Không tìm thấy khóa API đó.");

        Add(
            ServerMessageKeys.ResponseNotificationMailSubject,
            "アンケートに新しい回答があります",
            "New survey responses",
            "Có câu trả lời khảo sát mới");

        Add(
            ServerMessageKeys.ResponseNotificationMailBody,
            "アンケート「{0}」に新しい回答が {1} 件届きました。\n"
            + "集計期間（UTC）: {2} ～ {3}\n\n"
            + "回答内容は Pleasanter で確認してください。",
            "The survey \"{0}\" received {1} new response(s).\n"
            + "Period (UTC): {2} to {3}\n\n"
            + "View the response content in Pleasanter.",
            "Khảo sát “{0}” đã nhận được {1} câu trả lời mới.\n"
            + "Thời gian tổng hợp (UTC): {2} đến {3}\n\n"
            + "Vui lòng kiểm tra nội dung câu trả lời trong Pleasanter.");

        Add(
            ServerMessageKeys.RemovedSurvey,
            "削除されたアンケート",
            "Deleted survey",
            "Khảo sát đã xóa");

        // ---- アンケート -----------------------------------------------------
        Add(
            ServerMessageKeys.SurveyTitleRequired,
            "題名を入力してください。",
            "Enter a title.",
            "Vui lòng nhập tiêu đề.");

        Add(
            ServerMessageKeys.PleasanterSiteIdRequired,
            "Pleasanter のサイト ID を指定してください。",
            "Specify the Pleasanter site ID.",
            "Vui lòng chỉ định ID trang Pleasanter.");

        Add(
            ServerMessageKeys.DefinitionAndMappingRequired,
            "定義と割り当ての両方が必要です。",
            "Both the definition and the mapping are required.",
            "Cần có cả định nghĩa và ánh xạ.");

        Add(
            ServerMessageKeys.SurveyUpdatedByOther,
            "他の人がこのアンケートを更新しました。再読み込みしてください。",
            "Someone else updated this survey. Reload it.",
            "Người khác đã cập nhật khảo sát này. Vui lòng tải lại.");

        Add(
            ServerMessageKeys.QuestionImportSourceInvalid,
            "インポート元のアンケートを開けません。削除・アーカイブ・変更されていないか確認してください。",
            "The source survey cannot be opened. Check whether it was deleted, archived, or changed.",
            "Không thể mở khảo sát nguồn. Vui lòng kiểm tra xem khảo sát đã bị xóa, lưu trữ hoặc thay đổi chưa.");

        Add(
            ServerMessageKeys.QuestionImportSelectionRequired,
            "インポートする設問を 1 つ以上選んでください。",
            "Select at least one question to import.",
            "Vui lòng chọn ít nhất một câu hỏi để nhập.");

        Add(
            ServerMessageKeys.PublishBlockedByMapping,
            "公開できません。割り当ての不備を修正してください。",
            "Cannot publish. Fix the problems in the mapping first.",
            "Không thể công bố. Vui lòng sửa các vấn đề trong ánh xạ.");

        Add(
            ServerMessageKeys.PublishBlockedByFlow,
            "公開できません。分岐の不備を修正してください。",
            "Cannot publish. Fix the problems in the branching first.",
            "Không thể công bố. Vui lòng sửa các vấn đề trong phân nhánh.");

        Add(
            ServerMessageKeys.PublishBlockedBySettings,
            "公開できません。設問の設定に、回答できない指定があります。",
            "Cannot publish. Some questions have settings that no answer can satisfy.",
            "Không thể công bố. Một số cài đặt câu hỏi không cho phép câu trả lời nào.");

        Add(ServerMessageKeys.AutoReplyTestSubjectPrefix, "【試し送信】", "[Test] ", "【Gửi thử】");
        Add(
            ServerMessageKeys.AutoReplyTestLoginIdNotEmail,
            "ログイン ID がメールアドレスではないため、試し送信できません。",
            "Your sign-in ID is not an email address, so a test message cannot be sent.",
            "Không thể gửi thử vì ID đăng nhập không phải là địa chỉ email.");
        Add(
            ServerMessageKeys.AutoReplyFromLocalPartInvalid,
            "差出人アドレスの @ より前と、共通の差出人設定を確認してください。",
            "Check the part before @ and the shared sender configuration.",
            "Hãy kiểm tra phần trước @ và cấu hình người gửi chung.");
        Add(
            ServerMessageKeys.AutoReplyTestMailDisabled,
            "メールの送信がサーバ側で有効になっていないため、試し送信できません。",
            "Mail sending is not enabled on the server, so a test message cannot be sent.",
            "Không thể gửi thử vì tính năng gửi email chưa được bật trên máy chủ.");
        Add(
            ServerMessageKeys.AutoReplyTestQueueFailed,
            "試し送信を送信待ちへ登録できませんでした。",
            "The test message could not be queued.",
            "Không thể đưa thư gửi thử vào hàng đợi.");

        // ---- 招待メール（Issue #189）----------------------------------------
        // **平文で送る。** 書式は持たない（OutgoingMail が text/plain）
        Add(
            ServerMessageKeys.InvitationMailSubject,
            "アンケート管理画面への招待",
            "You have been invited to the questionnaire admin",
            "Bạn được mời đến trang quản lý khảo sát");

        Add(
            ServerMessageKeys.InvitationMailBody,
            "アンケートの管理画面への招待が届いています。\n\n"
            + "次の URL を開き、パスワードを決めてください。\n"
            + "{0}\n\n"
            + "期限: {1} (UTC)\n\n"
            + "このメールに心当たりが無ければ、URL を開かずに破棄してください。",
            "You have been invited to the questionnaire admin screen.\n\n"
            + "Open the following URL and choose your password.\n"
            + "{0}\n\n"
            + "Expires: {1} (UTC)\n\n"
            + "If you were not expecting this, discard this message without opening the URL.",
            "Bạn đã được mời đến trang quản lý khảo sát.\n\n"
            + "Hãy mở URL sau và đặt mật khẩu.\n"
            + "{0}\n\n"
            + "Hết hạn: {1} (UTC)\n\n"
            + "Nếu bạn không mong đợi email này, hãy xóa thư mà không mở URL.");

        Add(
            ServerMessageKeys.PublishBlockedByAutoReply,
            "公開できません。自動返信メールの設定では、メールを送れません。",
            "Cannot publish. The auto-reply settings cannot send an email.",
            "Không thể công bố. Cài đặt trả lời tự động không thể gửi email.");

        Add(
            ServerMessageKeys.PublishBlockedByLookup,
            "公開できません。ルックアップの設定に不備があります。",
            "Cannot publish. The lookup settings have problems.",
            "Không thể công bố. Cài đặt tra cứu có vấn đề.");

        Add(
            ServerMessageKeys.LookupCredentialInvalid,
            "API キーを入力してください（空・512 文字超・制御文字は使えません）。",
            "Enter an API key (empty values, more than 512 characters and control characters are not allowed).",
            "Hãy nhập khóa API (không được để trống, quá 512 ký tự hoặc chứa ký tự điều khiển).");

        Add(
            ServerMessageKeys.LookupSettingsForbidden,
            "ルックアップの設定を変更できるのは、アンケート管理者だけです。",
            "Only a survey administrator can change the lookup settings.",
            "Chỉ quản trị viên khảo sát mới có thể thay đổi cài đặt tra cứu.");

        Add(
            ServerMessageKeys.NoAnswerableQuestion,
            "回答できる設問がありません。",
            "There is no question that can be answered.",
            "Không có câu hỏi nào có thể trả lời.");

        Add(
            ServerMessageKeys.NotPublishedYet,
            "まだ公開されていません。",
            "This survey has not been published yet.",
            "Khảo sát này chưa được công bố.");

        Add(
            ServerMessageKeys.VersionAlreadyPublished,
            "この版はすでに公開されています。再読み込みしてから、もう一度お試しください。",
            "This version has already been published. Reload and try again.",
            "Phiên bản này đã được công bố. Vui lòng tải lại rồi thử lại.");

        Add(
            ServerMessageKeys.InvalidSurveyStatus,
            "現在の状態ではこの操作を行えません。再読み込みしてください。",
            "This action is not available in the current state. Reload the page.",
            "Không thể thực hiện thao tác này ở trạng thái hiện tại. Vui lòng tải lại trang.");

        Add(
            ServerMessageKeys.SurveyArchived,
            "このアンケートはアーカイブ済みです。復元してから変更してください。",
            "This survey is archived. Restore it before making changes.",
            "Khảo sát này đã được lưu trữ. Vui lòng khôi phục trước khi thay đổi.");

        Add(
            ServerMessageKeys.InvalidArchiveState,
            "アーカイブの状態がすでに変わっています。再読み込みしてください。",
            "The archive state has already changed. Reload the page.",
            "Trạng thái lưu trữ đã thay đổi. Vui lòng tải lại trang.");

        Add(
            ServerMessageKeys.SurveyDeleteRequiresArchive,
            "完全に削除できるのはアーカイブ済みのアンケートだけです。先にアーカイブしてください。",
            "Only archived surveys can be permanently deleted. Archive this survey first.",
            "Chỉ có thể xóa vĩnh viễn các khảo sát đã lưu trữ. Vui lòng lưu trữ khảo sát này trước.");

        Add(
            ServerMessageKeys.SurveyDeleteTitleMismatch,
            "入力した題名がアンケートの題名と一致しません。",
            "The title you entered does not match the survey title.",
            "Tiêu đề đã nhập không khớp với tiêu đề khảo sát.");

        Add(
            ServerMessageKeys.TestResponsesCountChanged,
            "画面に出ていた件数と今の件数が違うため、何も削除していません。再読み込みしてください。",
            "The number of test responses no longer matches what the screen showed. Nothing was deleted. Reload the page.",
            "Số phản hồi thử nghiệm không còn khớp với số hiển thị trên màn hình. Chưa xóa gì. Vui lòng tải lại trang.");

        Add(
            ServerMessageKeys.TestResponsesNotVerifiable,
            "このアンケートには回答 JSON 列が無く、削除してよいレコードかを確かめられないため、何も削除していません。",
            "This survey has no response JSON column, so the records to delete cannot be verified. Nothing was deleted.",
            "Khảo sát này không có cột JSON câu trả lời nên không thể xác minh bản ghi cần xóa. Chưa xóa gì.");

        Add(
            ServerMessageKeys.TestResponsesForbidden,
            "Pleasanter が削除を断りました。API キーのユーザーにレコードの削除権限があるか確認してください。",
            "Pleasanter refused the deletion. Check that the API key's user is allowed to delete records.",
            "Pleasanter đã từ chối việc xóa. Hãy kiểm tra người dùng của khóa API có quyền xóa bản ghi.");

        Add(
            ServerMessageKeys.SurveyDeleteBlockedByPendingDelivery,
            "送信待ちまたは送信中の回答・メールが残っているため、完全に削除できません。",
            "This survey cannot be permanently deleted while responses or mail are pending or being sent.",
            "Không thể xóa vĩnh viễn khảo sát này khi vẫn còn câu trả lời hoặc email đang chờ gửi hoặc đang được gửi.");

        Add(
            ServerMessageKeys.SiteIdLockedAfterPublish,
            "本公開したアンケートの Pleasanter サイト ID は変更できません。",
            "The Pleasanter site ID cannot be changed after production publication.",
            "Không thể thay đổi ID trang Pleasanter sau khi khảo sát được công bố chính thức.");

        Add(
            ServerMessageKeys.SiteIdBlockedByPendingResponses,
            "送信待ちの回答が残っているため、Pleasanter サイト ID を変更できません。",
            "The Pleasanter site ID cannot be changed while responses are waiting to be sent.",
            "Không thể thay đổi ID trang Pleasanter khi còn câu trả lời đang chờ gửi.");

        Add(
            ServerMessageKeys.DuplicateSiteIdMustDiffer,
            "複製先には、元とは別の Pleasanter のサイト ID を指定してください。",
            "Specify a Pleasanter site ID other than the one the original survey writes to.",
            "Vui lòng chỉ định ID trang Pleasanter khác với khảo sát gốc.");

        Add(
            ServerMessageKeys.SurveyIsTemplate,
            "これはテンプレートです。テンプレートは公開できません。"
                + "テンプレートからアンケートを作成してください。",
            "This is a template. Templates cannot be published. Create a survey from it first.",
            "Đây là mẫu. Không thể công bố mẫu. Vui lòng tạo khảo sát từ mẫu.");

        // ---- エクスポート・インポート（Issue #1009） ------------------------------
        Add(
            ServerMessageKeys.SurveyImportInvalid,
            "インポートできないファイルです。この製品がエクスポートした JSON か、大きさと版を確認してください。",
            "This file cannot be imported. Check that it is a JSON exported by this product, and its size and version.",
            "Không thể nhập tệp này. Hãy kiểm tra tệp là JSON do sản phẩm này xuất ra, cũng như kích thước và phiên bản.");

        Add(
            ServerMessageKeys.SurveyImportBlocked,
            "インポートできません。公開前の検査と同じ基準で、不備が見つかりました。",
            "The survey cannot be imported. Problems were found by the same checks as before publishing.",
            "Không thể nhập. Đã phát hiện vấn đề theo cùng tiêu chuẩn với kiểm tra trước khi công bố.");

        // ---- テンプレート ---------------------------------------------------
        Add(
            ServerMessageKeys.TemplateSourceRequired,
            "テンプレートの元にするアンケートを指定してください。",
            "Specify the survey to make a template from.",
            "Vui lòng chỉ định khảo sát để tạo mẫu.");

        // ---- テーマ ---------------------------------------------------------
        Add(
            ServerMessageKeys.ThemeColorInvalid,
            "色は #rrggbb の形式で指定してください。",
            "Specify colors in the #rrggbb form.",
            "Vui lòng chỉ định màu theo định dạng #rrggbb.");

        Add(
            ServerMessageKeys.EmbedHostNotAllowed,
            "埋め込み先が、許可された配信元に入っていません。管理者へ配信元の追加を依頼してください。",
            "The embedded URL is not in the allowed sources. Ask an administrator to add it.",
            "Nguồn nhúng không nằm trong các nguồn được phép. Vui lòng yêu cầu quản trị viên thêm nguồn.");

        Add(
            ServerMessageKeys.HeaderImageRejected,
            "この画像は使用できません。PNG・JPEG・GIF・WebP の 2 MB 以内の画像を選んでください。",
            "That image cannot be used. Choose a PNG, JPEG, GIF or WebP image of up to 2 MB.",
            "Không thể sử dụng hình ảnh này. Vui lòng chọn hình ảnh PNG, JPEG, GIF hoặc WebP có dung lượng tối đa 2 MB.");

        Add(
            ServerMessageKeys.ContentAssetRejected,
            "この配布物は使用できません。許可された形式と容量を確認してください。",
            "That asset cannot be used. Check the allowed file types and size limit.",
            "Không thể sử dụng tài liệu phân phối này. Vui lòng kiểm tra định dạng và dung lượng được phép.");

        Add(
            ServerMessageKeys.ContentAssetLimitReached,
            "このアンケートへ保存できる配布物の上限に達しています。",
            "This survey has reached its asset limit.",
            "Đã đạt giới hạn tài liệu phân phối có thể lưu cho khảo sát này.");

        Add(
            ServerMessageKeys.AssetScannerUnavailable,
            "ウイルス検査を利用できないため、配布物を保存できません。管理者へ連絡してください。",
            "The asset cannot be saved because virus scanning is unavailable. Contact an administrator.",
            "Không thể lưu tài liệu phân phối vì không thể sử dụng tính năng quét vi-rút. Vui lòng liên hệ quản trị viên.");

        // ---- 回答数の上限 ---------------------------------------------------
        Add(
            ServerMessageKeys.ResponseLimitMustBePositive,
            "回答数の上限は 1 以上にしてください。上限を設けない場合は空欄にしてください。",
            "The response limit must be at least 1. Leave it empty for no limit.",
            "Giới hạn số câu trả lời phải từ 1 trở lên. Để trống nếu không đặt giới hạn.");

        Add(
            ServerMessageKeys.AcceptPeriodInvalid,
            "受付の終了日時は、開始日時より後にしてください。",
            "The closing time must be later than the opening time.",
            "Thời điểm kết thúc phải sau thời điểm bắt đầu.");

        Add(
            ServerMessageKeys.ResponseLimitReached,
            "回答数が上限に達しています（{0} / {1} 件）。"
            + "再開するには、先に上限を引き上げてください。",
            "The response limit has been reached ({0} of {1}). "
            + "Raise the limit before resuming.",
            "Số câu trả lời đã đạt giới hạn ({0} / {1}). Hãy tăng giới hạn trước khi tiếp tục.");

        // ---- 送信状況 -------------------------------------------------------
        Add(
            ServerMessageKeys.ResponseTokenRequired,
            "戻す回答を指定してください。",
            "Specify which response to put back.",
            "Vui lòng chỉ định câu trả lời cần đưa trở lại.");

        Add(
            ServerMessageKeys.DeadLetterNotFound,
            "その回答は見つかりません。すでに送信待ちに戻されたか、送信が完了した可能性があります。",
            "That response was not found. It may have already been put back, or it may have been sent.",
            "Không tìm thấy câu trả lời đó. Có thể câu trả lời đã được đưa lại vào hàng đợi hoặc đã gửi xong.");

        // ---- 設定・保守・アンケートの応答（Issue #605） ------------------------------
        Add(
            ServerMessageKeys.SettingsValuesRequired,
            "設定値を指定してください。",
            "Specify the setting values.",
            "Vui lòng chỉ định giá trị cài đặt.");

        Add(
            ServerMessageKeys.PleasanterConnectionRequired,
            "Pleasanter の URL と API キーを指定してください。",
            "Specify the Pleasanter URL and API key.",
            "Vui lòng chỉ định URL và khóa API của Pleasanter.");

        Add(
            ServerMessageKeys.PleasanterConfigurationInvalid,
            "Pleasanter への接続先（BaseUrl）の設定が使えません。https（ループバックだけ http 可）で、資格情報・クエリ・フラグメントを含めずに指定してください。",
            "The Pleasanter connection URL (BaseUrl) setting cannot be used. Specify an https URL (http is allowed only for loopback) without credentials, query or fragment.",
            "Không thể sử dụng cấu hình URL kết nối Pleasanter (BaseUrl). Hãy chỉ định URL https (chỉ loopback mới được dùng http), không kèm thông tin xác thực, truy vấn hoặc đoạn.");

        Add(
            ServerMessageKeys.PleasanterConnectionFailed,
            "Pleasanter へ接続できませんでした。URL、API キー、接続先の状態をご確認ください。",
            "Could not connect to Pleasanter. Check the URL, the API key and the state of the server.",
            "Không thể kết nối đến Pleasanter. Vui lòng kiểm tra URL, khóa API và trạng thái của máy chủ.");

        Add(
            ServerMessageKeys.SettingsTestSendLoginIdNotEmail,
            "ログイン ID がメールアドレスではないため、試験送信できません。",
            "The sign-in ID is not an email address, so a test message cannot be sent.",
            "ID đăng nhập không phải là địa chỉ email nên không thể gửi thử.");

        Add(
            ServerMessageKeys.MaintenanceMessageTooLong,
            "メッセージは{0}文字以内で入力してください。",
            "Enter a message of {0} characters or fewer.",
            "Vui lòng nhập thông báo không quá {0} ký tự.");

        Add(
            ServerMessageKeys.SettingKeyNotManaged,
            "管理対象ではない設定です: {0}",
            "This setting is not managed: {0}",
            "Đây không phải là cài đặt được quản lý: {0}");

        Add(
            ServerMessageKeys.SettingFixedExternally,
            "設定「{0}」は外部設定で固定されているため、画面から変更できません。",
            "The setting “{0}” is fixed by external configuration and cannot be changed from the screen.",
            "Cài đặt “{0}” được cố định bởi cấu hình bên ngoài nên không thể thay đổi từ màn hình.");

        Add(
            ServerMessageKeys.ProofOfWorkRangeInvalid,
            "proof-of-work の探索下限は探索上限以下で指定してください。",
            "The proof-of-work minimum search value must not exceed the maximum.",
            "Giá trị tìm kiếm tối thiểu của proof-of-work không được lớn hơn giá trị tối đa.");

        Add(
            ServerMessageKeys.LinkedSitesUnreachable,
            "リンク先のサイトを引けませんでした。相手サイト ID か、API キーの利用者の権限を確認してください。",
            "The linked site could not be retrieved. Check the target site ID and the permissions of the API key's user.",
            "Không thể truy xuất trang được liên kết. Vui lòng kiểm tra ID trang đích và quyền của người dùng khóa API.");

        Add(
            ServerMessageKeys.SiteSettingsNotReadable,
            "回答の保存先サイトの設定を読めません。Pleasanter 1.5.10.0 以降は、サイトを管理できない API キーの利用者にサイトの設定を返しません。API キーの利用者に、このサイトの管理権限を付けてください。",
            "The settings of the answer destination site cannot be read. Pleasanter 1.5.10.0 and later do not return site settings to an API key user who cannot manage the site. Grant the API key user manage permission on this site.",
            "Không thể đọc cài đặt của trang lưu câu trả lời. Từ Pleasanter 1.5.10.0, cài đặt trang không được trả về cho người dùng khóa API không có quyền quản lý trang. Hãy cấp quyền quản lý trang này cho người dùng khóa API.");

        Add(
            ServerMessageKeys.FallbackLanguageUnsupported,
            "落とし先の言語に対応していない言語コードが指定されています。",
            "The fallback language code is not a supported language.",
            "Mã ngôn ngữ dự phòng không phải là ngôn ngữ được hỗ trợ.");

        Add(
            ServerMessageKeys.PleasanterSiteWriteFailed,
            "Pleasanter でサイトを作成または更新できませんでした。権限と設定を確認してください。",
            "The site could not be created or updated in Pleasanter. Check the permissions and settings.",
            "Không thể tạo hoặc cập nhật trang trong Pleasanter. Vui lòng kiểm tra quyền và cấu hình.");

        // ---- 設定の検証（Issue #607） --------------------------------------------
        Add(
            ServerMessageKeys.SettingValueTooLong,
            "{0} は {1} 文字以内で入力してください。",
            "{0}: enter {1} characters or fewer.",
            "{0}: vui lòng nhập tối đa {1} ký tự.");

        Add(
            ServerMessageKeys.SettingNotBoolean,
            "{0} は真偽値（true / false）で指定してください。",
            "{0}: specify true or false.",
            "{0}: vui lòng chỉ định true hoặc false.");

        Add(
            ServerMessageKeys.SettingNotInteger,
            "{0} は整数で指定してください。",
            "{0}: specify an integer.",
            "{0}: vui lòng chỉ định một số nguyên.");

        Add(
            ServerMessageKeys.SettingBelowMinimum,
            "{0} は {1} 以上で指定してください。",
            "{0}: specify {1} or more.",
            "{0}: vui lòng chỉ định từ {1} trở lên.");

        Add(
            ServerMessageKeys.SettingAboveMaximum,
            "{0} は {1} 以下で指定してください。",
            "{0}: specify {1} or less.",
            "{0}: vui lòng chỉ định từ {1} trở xuống.");

        Add(
            ServerMessageKeys.MailFromAddressRequired,
            "メール送信を有効にするには差出人メールアドレスが必要です。",
            "A sender email address is required to enable mail sending.",
            "Cần có địa chỉ email người gửi để bật chức năng gửi email.");

        Add(
            ServerMessageKeys.MailBaseUrlRequired,
            "メール送信を有効にするには公開 URL が必要です。",
            "A public URL is required to enable mail sending.",
            "Cần có URL công khai để bật chức năng gửi email.");

        Add(
            ServerMessageKeys.SmtpHostRequired,
            "SMTP を使うには SMTP サーバーが必要です。",
            "An SMTP server is required to use SMTP.",
            "Cần có máy chủ SMTP để sử dụng SMTP.");

        Add(
            ServerMessageKeys.SesRegionRequired,
            "Amazon SES を使うにはリージョンが必要です。",
            "A region is required to use Amazon SES.",
            "Cần có khu vực (region) để sử dụng Amazon SES.");

        Add(
            ServerMessageKeys.AcsEndpointRequired,
            "Azure Communication Services を使うにはエンドポイントが必要です。",
            "An endpoint is required to use Azure Communication Services.",
            "Cần có điểm cuối (endpoint) để sử dụng Azure Communication Services.");

        Add(
            ServerMessageKeys.MailTransportInvalid,
            "送信方式は Smtp、AmazonSes、AzureCommunicationServices から選んでください。",
            "Choose the sending method from Smtp, AmazonSes or AzureCommunicationServices.",
            "Vui lòng chọn phương thức gửi từ Smtp, AmazonSes hoặc AzureCommunicationServices.");

        Add(
            ServerMessageKeys.SmtpSecurityInvalid,
            "SMTP の暗号化は StartTls、ImplicitTls、None から選んでください。",
            "Choose the SMTP encryption from StartTls, ImplicitTls or None.",
            "Vui lòng chọn mã hóa SMTP từ StartTls, ImplicitTls hoặc None.");

        Add(
            ServerMessageKeys.MailAddressInvalid,
            "メールアドレスの形式が正しくありません。",
            "The email address format is not valid.",
            "Định dạng địa chỉ email không hợp lệ.");

        Add(
            ServerMessageKeys.HttpsUrlRequired,
            "HTTPS の絶対 URL を入力してください。",
            "Enter an absolute HTTPS URL.",
            "Vui lòng nhập URL tuyệt đối dùng HTTPS.");

        Add(
            ServerMessageKeys.HttpUrlRequired,
            "http:// または https:// から始まる絶対 URL を入力してください。",
            "Enter an absolute URL that starts with http:// or https://.",
            "Vui lòng nhập URL tuyệt đối bắt đầu bằng http:// hoặc https://.");

        Add(
            ServerMessageKeys.PleasanterUrlInvalid,
            "Pleasanter の URL は http または https の絶対 URL で指定してください。",
            "Specify the Pleasanter URL as an absolute http or https URL.",
            "Vui lòng chỉ định URL của Pleasanter là URL tuyệt đối http hoặc https.");

        Add(
            ServerMessageKeys.PleasanterApiVersionInvalid,
            "Pleasanter API バージョンは 0 より大きい数値で指定してください。",
            "Specify the Pleasanter API version as a number greater than 0.",
            "Vui lòng chỉ định phiên bản API Pleasanter là số lớn hơn 0.");

        Add(
            ServerMessageKeys.PleasanterTimeZoneRequired,
            "Pleasanter API キー利用者のタイムゾーンを指定してください。",
            "Specify the time zone of the Pleasanter API key user.",
            "Vui lòng chỉ định múi giờ của người dùng khóa API Pleasanter.");

        Add(
            ServerMessageKeys.PleasanterTimeZoneNotFound,
            "Pleasanter API キー利用者のタイムゾーンが見つかりません。",
            "The time zone of the Pleasanter API key user was not found.",
            "Không tìm thấy múi giờ của người dùng khóa API Pleasanter.");

        Add(
            ServerMessageKeys.DefaultTimeZoneRequired,
            "既定タイムゾーンは空にできません。",
            "The default time zone cannot be empty.",
            "Múi giờ mặc định không được để trống.");

        Add(
            ServerMessageKeys.TimeZoneIdUnresolved,
            "タイムゾーン ID を解釈できません: {0}",
            "The time zone ID could not be resolved: {0}",
            "Không thể phân giải ID múi giờ: {0}");

        Add(
            ServerMessageKeys.TimeZoneIdInvalid,
            "タイムゾーン ID が不正です: {0}",
            "The time zone ID is invalid: {0}",
            "ID múi giờ không hợp lệ: {0}");

        Add(
            ServerMessageKeys.AssetExtensionsEmpty,
            "配布資産の許可拡張子は空にできません。",
            "The allowed extensions for distributed assets cannot be empty.",
            "Danh sách phần mở rộng được phép của tài sản phân phối không được để trống.");

        Add(
            ServerMessageKeys.AssetExtensionNotAllowed,
            "配布資産へ許可できない拡張子です: {0}",
            "This extension cannot be allowed for distributed assets: {0}",
            "Không thể cho phép phần mở rộng này cho tài sản phân phối: {0}");

        Add(
            ServerMessageKeys.AttachmentExtensionsEmpty,
            "回答添付の許可拡張子は空にできません。",
            "The allowed extensions for response attachments cannot be empty.",
            "Danh sách phần mở rộng được phép của tệp đính kèm câu trả lời không được để trống.");

        Add(
            ServerMessageKeys.ColorSchemeInvalid,
            "回答画面の配色固定は System、Light、Dark のいずれかで指定してください。",
            "Specify the fixed color scheme of the answer screen as System, Light or Dark.",
            "Vui lòng chỉ định bảng màu cố định của màn hình trả lời là System, Light hoặc Dark.");

        Add(
            ServerMessageKeys.EmbedHostsInvalid,
            "埋め込み先は www.example.net または *.example.net の形式で、カンマ区切りで指定してください。",
            "Specify embedding hosts as www.example.net or *.example.net, separated by commas.",
            "Vui lòng chỉ định nơi nhúng theo dạng www.example.net hoặc *.example.net, phân cách bằng dấu phẩy.");

        return catalog.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
