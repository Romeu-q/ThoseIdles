using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

namespace ThoseIdles.Launcher.Services;

/// <summary>
/// Pacote embutido do cliente ThoseIdles.exe dentro do próprio ThoseIdlesLauncher.exe ("BundledApp.pak"):
///  - bytes 0..7:   tamanho original descomprimido (Int64 little-endian) para barra de progresso exata;
///  - bytes 8..39:  SHA-256 original (32 bytes) para conferência criptográfica ao extrair;
///  - bytes 40..N:  ThoseIdles.exe comprimido com GZip.
/// Assim a Release do GitHub precisa disponibilizar SOMENTE o ThoseIdlesLauncher.exe para download:
/// na instalação inicial ele extrai o cliente localmente (mantendo o ThoseIdles.exe descomprimido no disco
/// para economizar RAM em execução), e nas atualizações futuras baixa o novo Launcher com barra de progresso,
/// troca a si mesmo e extrai o novo cliente automaticamente.
/// </summary>
public static class EmbeddedAppPayload
{
    public const string ResourceName = "BundledApp.pak";

    public static bool IsAvailable =>
        Assembly.GetExecutingAssembly().GetManifestResourceInfo(ResourceName) is not null;

    public static Version BundledVersion => ReleaseService.LauncherVersion;

    public static async Task<(bool Ok, string Message)> ExtractAndVerifyAsync(
        string destinationPath,
        IProgress<DownloadProgress>? progress,
        IProgress<string>? phaseProgress,
        CancellationToken ct)
    {
        await using var raw = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        if (raw is null)
            return (false, "Este executável do Launcher não traz o pacote embutido do ThoseIdles.");

        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var part = destinationPath + ".part";

        try
        {
            phaseProgress?.Report($"Extraindo ThoseIdles v{BundledVersion.ToString(3)}…");

            var header = new byte[40];
            await raw.ReadExactlyAsync(header, ct);
            var totalBytes = BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(0, 8));
            var expectedSha = Convert.ToHexString(header.AsSpan(8, 32)).ToLowerInvariant();

            using var sha = SHA256.Create();
            var sw = Stopwatch.StartNew();
            var lastReportMs = 0L;

            await using (var gz = new GZipStream(raw, CompressionMode.Decompress, leaveOpen: true))
            await using (var output = File.Create(part))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await gz.ReadAsync(buffer, ct)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    sha.TransformBlock(buffer, 0, read, null, 0);
                    done += read;

                    var now = sw.ElapsedMilliseconds;
                    if (now - lastReportMs >= 60 || (totalBytes > 0 && done >= totalBytes))
                    {
                        lastReportMs = now;
                        var secs = Math.Max(0.05, sw.Elapsed.TotalSeconds);
                        var frac = totalBytes > 0 ? Math.Clamp((double)done / totalBytes, 0, 1) : 0;
                        progress?.Report(new DownloadProgress(frac, done, totalBytes, done / secs));
                    }
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                var secsFinal = Math.Max(0.05, sw.Elapsed.TotalSeconds);
                progress?.Report(new DownloadProgress(1.0, done, totalBytes > 0 ? totalBytes : done, done / secsFinal));
            }

            phaseProgress?.Report("Conferindo integridade do cliente extraído…");
            var actualSha = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
            if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                return Fail($"SHA-256 do pacote embutido não confere ({actualSha[..12]}… ≠ {expectedSha[..12]}…).");

            var info = FileVersionInfo.GetVersionInfo(part);
            if (!string.Equals(info.ProductName, ReleaseService.AppProductName, StringComparison.OrdinalIgnoreCase))
                return Fail($"Pacote extraído inválido ({info.ProductName ?? "desconhecido"}).");
            if (!Version.TryParse(info.FileVersion, out var fv) || ReleaseService.Normalize(fv) != BundledVersion)
                return Fail($"Versão do pacote ({info.FileVersion ?? "ausente"}) difere do Launcher (v{BundledVersion}).");

            ReleaseService.ReplaceFileSafely(part, destinationPath);
            LauncherLog.Info($"ThoseIdles v{BundledVersion} extraído do pacote interno (SHA-256 {actualSha[..16]}…).");
            return (true, "ok");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Cleanup(part);
            return (false, "Instalação cancelada.");
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }

        (bool, string) Fail(string why)
        {
            Cleanup(part);
            LauncherLog.Warn($"Falha ao extrair pacote interno: {why}");
            return (false, why);
        }

        static void Cleanup(string p)
        {
            try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
    }
}
