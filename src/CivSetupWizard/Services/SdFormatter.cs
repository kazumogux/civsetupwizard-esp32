using System.Diagnostics;
using CivSetup.Core.Localization;
using CivSetup.Core.SdCard;

namespace CivSetupWizard.Services;

/// <summary>
/// Windows 標準の format.com で SD カードを FAT32 にクイックフォーマットする。
/// 破壊的操作: 呼び出し側で対象判定と明示確認を済ませること。
/// 管理者権限への昇格は勝手に行わない（失敗時は案内を出す）。
/// </summary>
internal static class SdFormatter
{
    public sealed record Result(bool Ok, Msg Message);

    public static async Task<Result> FormatFat32Async(
        string rootPath,
        CancellationToken cancellationToken)
    {
        var letter = SdFormat.DriveLetter(rootPath);
        if (letter is null)
        {
            return new Result(false, Msg.Of("sd.format.failed", "InvalidDrive", rootPath));
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System), "format.com"),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in SdFormat.FormatArguments(rootPath))
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new Result(false, Msg.Of("sd.format.failed", "StartFailed", letter));
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            return new Result(false, Msg.Of("sd.format.failed", ex.GetType().Name, ex.Message));
        }

        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // 既に終了している。
            }

            throw;
        }

        var output = (await outputTask.ConfigureAwait(false) + await errorTask.ConfigureAwait(false)).Trim();
        if (process.ExitCode != 0)
        {
            var tail = output.Length > 300 ? output[^300..] : output;
            return new Result(
                false,
                Msg.Of("sd.format.failed", process.ExitCode.ToString(), tail.Replace("\r", " ").Replace("\n", " ")));
        }

        return new Result(true, Msg.Of("sd.format.done", letter));
    }
}
