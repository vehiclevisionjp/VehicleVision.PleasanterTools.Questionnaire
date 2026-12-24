namespace VehicleVision.PleasanterTools.Questionnaire.Web;

/// <summary>Core.Web の Web 層の部品へ渡す、本アプリの設定名。</summary>
/// <remarks>
/// サブパス配置（<c>PathBaseOptions</c>・<c>UseStrictPathBase</c>）・信頼プロキシ（<c>ForwardedProxyNetworks</c>）・
/// 送信元の制限（<c>EndpointNetworkRestrictions</c>）・静的配信のキャッシュ（<c>StaticCachePolicy</c>）・
/// HTTP の許可（<c>TransportSecurityOptions</c>）の実装は Core.Web が持つ。**設定の名前と対象の経路は本アプリが決める。**
/// </remarks>
public static class WebSettingNames
{
    /// <summary>本アプリを置くサブパス。</summary>
    public const string PathBase = "QUESTIONNAIRE_PATH_BASE";

    /// <summary>信頼するリバースプロキシのネットワーク（カンマ区切りの CIDR）。</summary>
    public const string ForwardedNetworks = "QUESTIONNAIRE_FORWARDED_NETWORKS";

    /// <summary>生存確認と DB 接続確認を許すネットワーク。</summary>
    public const string HealthNetworks = "QUESTIONNAIRE_HEALTH_NETWORKS";

    /// <summary>監視 API を許すネットワーク。</summary>
    public const string MonitoringNetworks = "QUESTIONNAIRE_MONITORING_NETWORKS";

    /// <summary>OpenAPI 文書と API リファレンス画面を許すネットワーク。</summary>
    public const string OpenApiNetworks = "QUESTIONNAIRE_OPENAPI_NETWORKS";

    /// <summary>HTTP でも通信を許すか。</summary>
    public const string AllowInsecure = "QUESTIONNAIRE_ALLOW_INSECURE";
}

/// <summary>本アプリの、送信元ネットワークを絞る経路。</summary>
public static class EndpointNetworkRules
{
    /// <summary>生存確認・監視 API・OpenAPI の制限を読む。CIDR でない値があれば起動を止める。</summary>
    public static EndpointNetworkRestrictions FromConfiguration(IConfiguration configuration) =>
        EndpointNetworkRestrictions.FromConfiguration(
            configuration,
            WebSettingNames.HealthNetworks,
            new EndpointNetworkRule(WebSettingNames.MonitoringNetworks, ["/api/monitoring/status"]),
            new EndpointNetworkRule(WebSettingNames.OpenApiNetworks, ["/openapi", "/scalar"]));
}
