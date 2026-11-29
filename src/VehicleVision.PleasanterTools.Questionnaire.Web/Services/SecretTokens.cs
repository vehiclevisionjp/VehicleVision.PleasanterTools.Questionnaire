using System.Security.Cryptography;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>本アプリ固有の、秘密の乱数まわり。暗号化そのものは Core.Security の <c>SecretProtector</c> が持つ。</summary>
public static class SecretTokens
{
    /// <summary>新しいトークンを作る。**URL や環境変数へ安全に書ける形（URL 安全な Base64）にする。**</summary>
    public static string GenerateToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .TrimEnd('=')
        .Replace('+', '-')
        .Replace('/', '_');
}
