using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ThoseIdles.Launcher.Services;

public sealed record ReleaseAsset(string Name, string DownloadUrl, string? Sha256, long Size);

public sealed record ReleaseInfo(
    Version Version,
    string Tag,
    string Title,
    string Body,
    DateTimeOffset? PublishedAt,
    string HtmlUrl,
    ReleaseAsset? AppAsset,
    ReleaseAsset? LauncherAsset);

public readonly record struct DownloadProgress(double Fraction, long BytesReceived, long TotalBytes, double BytesPerSecond);

/// <summary>
/// Consulta as Releases oficiais do ThoseIdles no GitHub, baixa o executável com barra de progresso
/// em tempo real e valida origem, SHA-256, versão e ProductName antes de instalar.
/// </summary>
public static class ReleaseService
{
    public static string LatestReleaseApi { get; set; } = "https://api.github.com/repos/Romeu-q/ThoseIdles/releases/latest";
    public const string ReleasesPage = "https://github.com/Romeu-q/ThoseIdles/releases";
    public static string AllowedAssetPrefix { get; set; } = "https://github.com/Romeu-q/ThoseIdles/releases/download/";

    public const string AppProductName = "ThoseIdles";
    public const string LauncherProductName = "ThoseIdles Launcher";

    private static readonly Regex AppAssetRegex = new(@"^ThoseIdles(?!.*Launcher)[^/\\]*\.exe$", RegexOptions.IgnoreCase);
    private static readonly Regex LauncherAssetRegex = new(@"^ThoseIdlesLauncher[^/\\]*\.exe$", RegexOptions.IgnoreCase);

    public static Version LauncherVersion => Normalize(typeof(ReleaseService).Assembly.GetName().Version ?? new Version(1, 0, 0));

    public static Version Normalize(Version v) => new(Math.Max(v.Major, 0), Math.Max(v.Minor, 0), Math.Max(v.Build, 0));

    public static Version? GetExeVersion(string exePath, string? expectedProduct = null)
    {
        if (!File.Exists(exePath)) return null;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            if (expectedProduct is not null && !string.Equals(info.ProductName, expectedProduct, StringComparison.OrdinalIgnoreCase))
                return null;
            if (!Version.TryParse(info.FileVersion, out var v)) return null;
            return Normalize(v);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<(ReleaseInfo? Release, string? Error)> GetLatestAsync(CancellationToken ct)
    {
        try
        {
            using var http = CreateClient(TimeSpan.FromSeconds(20));
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await http.GetAsync(LatestReleaseApi, ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("draft", out var d) && d.GetBoolean())
                return (null, "A última Release é um rascunho.");
            if (root.TryGetProperty("prerelease", out var p) && p.GetBoolean())
                return (null, "A última Release é pré-lançamento.");

            var tag = root.TryGetProperty("tag_name", out var tn) ? tn.GetString() ?? "" : "";
            // A tag pode ser só o número maior ("v3"), que Version.TryParse não aceita.
            var tagNum = tag.Trim().TrimStart('v', 'V');
            Version? version = int.TryParse(tagNum, out var major) && major >= 0 ? new Version(major, 0, 0)
                : Version.TryParse(tagNum, out var tv) ? tv : null;
            if (version is null)
                return (null, $"Versão inválida na Release ({tag}).");

            var title = root.TryGetProperty("name", out var nm) ? nm.GetString() ?? tag : tag;
            if (string.IsNullOrWhiteSpace(title)) title = tag;
            var body = root.TryGetProperty("body", out var bd) ? bd.GetString() ?? "" : "";
            DateTimeOffset? published = root.TryGetProperty("published_at", out var pub)
                && DateTimeOffset.TryParse(pub.GetString(), out var dt) ? dt : null;

            var url = root.TryGetProperty("html_url", out var hu) ? hu.GetString() : null;
            if (url is null || !url.StartsWith(ReleasesPage + "/", StringComparison.OrdinalIgnoreCase))
                url = ReleasesPage;

            ReleaseAsset? appAsset = null;
            ReleaseAsset? launcherAsset = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    var dl = a.TryGetProperty("browser_download_url", out var b) ? b.GetString() : null;
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(dl)) continue;
                    if (!dl.StartsWith(AllowedAssetPrefix, StringComparison.OrdinalIgnoreCase)) continue;

                    var size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0;
                    var digest = a.TryGetProperty("digest", out var dg) ? dg.GetString() : null;
                    string? sha = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                        ? digest["sha256:".Length..].ToLowerInvariant()
                        : null;

                    var asset = new ReleaseAsset(name, dl, sha, size);

                    if (LauncherAssetRegex.IsMatch(name))
                    {
                        if (launcherAsset is null || string.Equals(name, "ThoseIdlesLauncher.exe", StringComparison.OrdinalIgnoreCase))
                            launcherAsset = asset;
                    }
                    else if (AppAssetRegex.IsMatch(name))
                    {
                        if (appAsset is null || string.Equals(name, "ThoseIdles.exe", StringComparison.OrdinalIgnoreCase))
                            appAsset = asset;
                    }
                }
            }

            return (new ReleaseInfo(Normalize(version), tag, title, body, published, url, appAsset, launcherAsset), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LauncherLog.Warn($"Falha ao consultar última Release: {ex.Message}");
            return (null, ex.Message);
        }
    }

    /// <summary>
    /// Baixa o ativo para <paramref name="destinationPath"/>, valida SHA-256, ProductName e versão.
    /// Se falhar ou for cancelado, remove o arquivo parcial e mantém o executável anterior intacto.
    /// </summary>
    public static async Task<(bool Ok, string Message)> DownloadAndVerifyAsync(
        ReleaseAsset asset,
        Version expectedVersion,
        string expectedProduct,
        string destinationPath,
        IProgress<DownloadProgress>? progress,
        IProgress<string>? phaseProgress,
        CancellationToken ct)
    {
        if (!asset.DownloadUrl.StartsWith(AllowedAssetPrefix, StringComparison.OrdinalIgnoreCase))
            return (false, "Endereço de download fora do repositório oficial.");

        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var part = destinationPath + ".part";

        try
        {
            phaseProgress?.Report($"Conectando para baixar {asset.Name}…");
            using var http = CreateClient(TimeSpan.FromMinutes(10));
            string? hashDelta = null;
            if (File.Exists(destinationPath) && expectedProduct == AppProductName)
            {
                try
                {
                    phaseProgress?.Report("Procurando o que mudou desde a sua versão…");
                    var swd = Stopwatch.StartNew();
                    var prog = new Progress<(long Feito, long Total, double Vel)>(x => { phaseProgress?.Report($"Baixando só o que mudou ({x.Total / 1048576.0:0.0} MB de {asset.Size / 1048576.0:0} MB)…"); progress?.Report(new DownloadProgress(x.Total > 0 ? (double)x.Feito / x.Total : 0, x.Feito, x.Total, x.Vel)); });
                    if (await DeltaUpdate.TryAsync(destinationPath, asset.DownloadUrl + ".zsync", asset.DownloadUrl, part, prog, http, ct))
                    {
                        await using var f = File.OpenRead(part);
                        hashDelta = Convert.ToHexString(await SHA256.HashDataAsync(f, ct)).ToLowerInvariant();
                        LauncherLog.Info($"Atualização por diferença concluída em {swd.Elapsed.TotalSeconds:0.0}s.");
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    LauncherLog.Info($"Atualização por diferença indisponível ({ex.Message}); baixando o arquivo inteiro.");
                    CleanupPart(part);
                }
            }
            string hash;
            if (hashDelta is not null) hash = hashDelta;
            else
            {
            using var resp = await http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            var total = resp.Content.Headers.ContentLength ?? asset.Size;
            using var sha = SHA256.Create();
            var sw = Stopwatch.StartNew();
            var lastReportMs = 0L;

            await using (var input = await resp.Content.ReadAsStreamAsync(ct))
            await using (var output = File.Create(part))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, ct)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    sha.TransformBlock(buffer, 0, read, null, 0);
                    done += read;

                    var now = sw.ElapsedMilliseconds;
                    if (now - lastReportMs >= 90 || (total > 0 && done >= total))
                    {
                        lastReportMs = now;
                        var secs = Math.Max(0.1, sw.Elapsed.TotalSeconds);
                        var frac = total > 0 ? Math.Clamp((double)done / total, 0, 1) : 0;
                        progress?.Report(new DownloadProgress(frac, done, total, done / secs));
                    }
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                var secsFinal = Math.Max(0.1, sw.Elapsed.TotalSeconds);
                progress?.Report(new DownloadProgress(1.0, done, total > 0 ? total : done, done / secsFinal));
            }

            hash = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
            }
            phaseProgress?.Report("Conferindo integridade (SHA-256 e versão)…");
            if (asset.Sha256 is not null && !string.Equals(hash, asset.Sha256, StringComparison.OrdinalIgnoreCase))
                return Fail($"SHA-256 não confere ({hash[..12]}… ≠ {asset.Sha256[..12]}…).");

            var info = FileVersionInfo.GetVersionInfo(part);
            if (!Version.TryParse(info.FileVersion, out var fv) || Normalize(fv) != Normalize(expectedVersion))
                return Fail($"A versão do arquivo ({info.FileVersion ?? "ausente"}) não confere com a Release (v{expectedVersion}).");

            if (!string.Equals(info.ProductName, expectedProduct, StringComparison.OrdinalIgnoreCase))
                return Fail($"O arquivo baixado não é o {expectedProduct} (produto: \"{info.ProductName ?? ""}\").");

            phaseProgress?.Report("Instalando arquivo verificado…");
            ReplaceFileSafely(part, destinationPath);

            LauncherLog.Info($"{asset.Name} v{expectedVersion} baixado e validado (SHA-256 {hash[..16]}…).");
            return (true, "ok");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            CleanupPart(part);
            return (false, "Download cancelado.");
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }

        (bool, string) Fail(string why)
        {
            CleanupPart(part);
            LauncherLog.Warn($"Download de {asset.Name} recusado: {why}");
            return (false, why);
        }
    }

    /// <summary>
    /// Substitui <paramref name="destination"/> por <paramref name="source"/> preservando rollback via .old.
    /// </summary>
    public static void ReplaceFileSafely(string source, string destination)
    {
        var old = destination + ".old";
        try { if (File.Exists(old)) File.Delete(old); } catch { }

        if (File.Exists(destination))
        {
            File.Move(destination, old);
            try
            {
                File.Move(source, destination);
            }
            catch
            {
                try { File.Move(old, destination); } catch { }
                throw;
            }
            try { File.Delete(old); } catch { }
        }
        else
        {
            File.Move(source, destination, overwrite: true);
        }
    }

    /// <summary>Converte o Markdown das notas de Release do GitHub em texto limpo e legível.</summary>
    public static string FormatReleaseNotes(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return "Nenhuma nota de atualização publicada para esta versão.";

        var sb = new StringBuilder();
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                sb.AppendLine().Append("▸ ").AppendLine(StripInlineMarkdown(line[4..].Trim()));
                continue;
            }
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                sb.AppendLine().Append("★ ").AppendLine(StripInlineMarkdown(line[3..].Trim()).ToUpperInvariant());
                continue;
            }
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                sb.AppendLine().AppendLine(StripInlineMarkdown(line[2..].Trim()));
                continue;
            }
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                var indent = line.Length - trimmed.Length;
                var prefix = indent >= 2 ? "    ◦ " : "  • ";
                sb.Append(prefix).AppendLine(StripInlineMarkdown(trimmed[2..].Trim()));
                continue;
            }
            sb.AppendLine(StripInlineMarkdown(line));
        }

        return Regex.Replace(sb.ToString().Trim(), @"\n{3,}", "\n\n");
    }

    private static string StripInlineMarkdown(string s)
    {
        // [texto](url) -> texto
        s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1");
        // **negrito** / __negrito__ / `código`
        s = Regex.Replace(s, @"\*\*([^*]+)\*\*", "$1");
        s = Regex.Replace(s, @"__([^_]+)__", "$1");
        s = s.Replace("`", "");
        return s;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024 * 1024):0.00} GB";
        if (bytes >= 1024L * 1024) return $"{bytes / (1024.0 * 1024):0.0} MB";
        if (bytes >= 1024L) return $"{bytes / 1024.0:0} KB";
        return $"{bytes} B";
    }

    private static void CleanupPart(string part)
    {
        try { if (File.Exists(part)) File.Delete(part); } catch { }
    }

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"ThoseIdlesLauncher/{LauncherVersion}");
        return http;
    }
}
