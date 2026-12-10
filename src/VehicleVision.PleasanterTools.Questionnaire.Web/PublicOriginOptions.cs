namespace VehicleVision.PleasanterTools.Questionnaire.Web;

/// <summary>リバースプロキシを経由して利用者が開く管理画面のオリジン。</summary>
public sealed class PublicOriginOptions
{
    public const string Setting = "QUESTIONNAIRE_PUBLIC_ORIGIN";

    private PublicOriginOptions(Uri? origin)
    {
        Origin = origin;
    }

    public Uri? Origin { get; }

    public static PublicOriginOptions FromConfiguration(IConfiguration configuration)
        => Parse(configuration[Setting]);

    internal static PublicOriginOptions Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new(null);
        }

        var text = value.Trim();
        const string prefix = "https://";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || text.Any(char.IsWhiteSpace)
            || text.Any(char.IsControl)
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || string.IsNullOrEmpty(uri.Host)
            || uri.Port <= 0
            || text[prefix.Length..].TrimEnd('/').IndexOfAny(['/', '\\', '?', '#', '@']) >= 0
            || text.EndsWith("//", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{Setting} must be an absolute HTTPS origin without a path, credentials, query, or fragment.");
        }

        return new(uri);
    }

    internal Uri SamlAcsUrl(HttpRequest request)
    {
        var authority = Origin?.GetLeftPart(UriPartial.Authority)
            ?? $"{request.Scheme}://{request.Host.ToUriComponent()}";
        return new Uri(authority + request.PathBase.Add("/api/admin/saml/acs").ToUriComponent());
    }
}
