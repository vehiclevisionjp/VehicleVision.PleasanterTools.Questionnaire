using Microsoft.Extensions.Configuration;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>
/// <c>QUESTIONNAIRE_*_FILE</c> で指定されたファイルを設定値として読み込む。
/// </summary>
/// <remarks>
/// Docker secrets と Kubernetes Secret のファイルマウントへ対応する。
/// 値は例外へ含めず、読み取り元のファイル内容もログへ渡さない。
/// </remarks>
public sealed class SecretFileConfigurationProvider : ConfigurationProvider
{
    /// <summary>受け付ける環境変数の接頭辞。</summary>
    public const string Prefix = "QUESTIONNAIRE_";

    /// <summary>ファイル指定を表す環境変数の接尾辞。</summary>
    public const string FileSuffix = "_FILE";

    /// <summary>秘密ファイルに許す最大サイズ。</summary>
    public const int MaximumFileSizeBytes = SecretFiles.MaximumFileSizeBytes;

    /// <inheritdoc />
    public override void Load()
    {
        // ファイルの読み取りと受理の条件は Core.Web の SecretFiles。Core へ渡す前に、本アプリの従来の扱いへそろえる
        var environment = new List<KeyValuePair<string, string?>>();
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is not string fileKey
                || entry.Value is not string path
                || !fileKey.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
                || !fileKey.EndsWith(FileSuffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Core は空・空白だけの *_FILE を指定なしとする。本アプリは絶対パスでないとして拒否するので、相対パスの形で渡す
            environment.Add(new KeyValuePair<string, string?>(fileKey, string.IsNullOrWhiteSpace(path) ? "." + path : path));

            var key = fileKey[..^FileSuffix.Length];
            if (Environment.GetEnvironmentVariable(key) is { } directValue)
            {
                environment.Add(new KeyValuePair<string, string?>(key, directValue));
            }
        }

        foreach (var (key, value) in SecretFiles.Read(environment, Prefix))
        {
            Data[key] = value;
        }
    }
}

/// <summary><see cref="SecretFileConfigurationProvider"/> を構成へ追加する拡張。</summary>
public static class SecretFileConfigurationExtensions
{
    /// <summary>環境変数で指定された秘密ファイルを設定値として積む。</summary>
    public static IConfigurationBuilder AddSecretFileEnvironmentVariables(
        this IConfigurationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.Add(new SecretFileConfigurationSource());
    }

    private sealed class SecretFileConfigurationSource : IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder) =>
            new SecretFileConfigurationProvider();
    }
}
