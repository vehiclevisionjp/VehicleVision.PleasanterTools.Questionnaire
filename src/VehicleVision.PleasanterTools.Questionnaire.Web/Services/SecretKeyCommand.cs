using VehicleVision.PleasanterTools.Core.Security;
using CoreSecretKeyCommand = VehicleVision.PleasanterTools.Core.Security.SecretKeyCommand;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>DB や Web サーバーを起動せず、運用者用の秘密鍵を生成する。</summary>
/// <remarks>
/// 鍵の生成とファイルの書き出しは Core.Security の <c>SecretKeyCommand</c>・<c>SecretKeyFile</c> が持つ（Issue #1102）。
/// ここには引数の読み取りと、終了コードへの対応だけを残す。
/// </remarks>
public static class SecretKeyCommand
{
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (args is ["--generate-secret-key"])
        {
            return CoreSecretKeyCommand.Run(null, output, error) ? 0 : 1;
        }

        if (args is not ["--generate-secret-key", "--output", var path]
            || string.IsNullOrWhiteSpace(path))
        {
            error.WriteLine("Usage: --generate-secret-key [--output <Security.local.json>]");
            return 1;
        }

        // 既存のファイルは、鍵の有無・他の設定にかかわらず上書きしない（CreateNew）
        return CoreSecretKeyCommand.Run(path, output, error, mode: SecretKeyFileMode.CreateNew) ? 0 : 1;
    }
}
