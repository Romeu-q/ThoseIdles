using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace ThoseIdles.Launcher.Services;

/// <summary>
/// Atualização por diferença (estilo zsync): a Release publica "ThoseIdles.exe.zsync" com o hash de cada
/// bloco de 16 KB do .exe novo. Procura esses blocos no .exe em uso (com soma rolante, que acha o bloco
/// mesmo se ele mudou de posição) e baixa só os que faltam, por pedaços (HTTP Range) do próprio .exe da Release.
/// Quem chama confere o SHA-256 do arquivo final; em qualquer falha volta para o download inteiro.
/// </summary>
internal static class DeltaUpdate
{
    private sealed record Manifesto(int Bloco, long Tamanho, byte[] Sha, uint[] Fraco, ulong[] Forte);

    public static async Task<bool> TryAsync(string atual, string manifestUrl, string assetUrl, string part, IProgress<(long Feito, long Total, double Vel)>? progress, HttpClient http, CancellationToken ct)
    {
        // atual = o ThoseIdles.exe já instalado
        if (!File.Exists(atual)) return false;
        var m = Ler(await http.GetByteArrayAsync(manifestUrl, ct));
        if (m is null) return false;
        int n = m.Fraco.Length, B = m.Bloco;

        // índice: hash fraco -> blocos (o último, curto, sempre é baixado)
        var idx = new Dictionary<uint, List<int>>();
        for (int i = 0; i < n - 1; i++)
        {
            if (!idx.TryGetValue(m.Fraco[i], out var l)) idx[m.Fraco[i]] = l = new();
            l.Add(i);
        }
        var origem = new long[n];
        Array.Fill(origem, -1);
        var velho = await File.ReadAllBytesAsync(atual, ct);
        await Task.Run(() => Procurar(velho, m, idx, origem), ct);

        // blocos que faltam -> faixas contíguas (junta buracos pequenos)
        var faixas = new List<(int Ini, int Fim)>();
        for (int i = 0; i < n; i++)
        {
            if (origem[i] >= 0) continue;
            if (faixas.Count > 0 && faixas[^1].Fim >= i - 2) faixas[^1] = (faixas[^1].Ini, i);
            else faixas.Add((i, i));
        }
        long faltam = faixas.Sum(f => Math.Min(m.Tamanho, (long)(f.Fim + 1) * B) - (long)f.Ini * B);
        LauncherLog.Info($"Atualização por diferença: {origem.Count(o => o >= 0)}/{n} blocos já estão aqui; baixando {faltam / 1024} KB em {faixas.Count} pedaços.");
        if (faltam > m.Tamanho * 0.7) return false; // mudou quase tudo: o download inteiro é mais simples

        progress?.Report((0, faltam, 0));
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        var baixado = new Dictionary<int, byte[]>();
        long feitos = 0;
        using var sem = new SemaphoreSlim(4);
        await Task.WhenAll(faixas.Select(async f =>
        {
            await sem.WaitAsync(ct);
            try
            {
                long ini = (long)f.Ini * B, fim = Math.Min(m.Tamanho, (long)(f.Fim + 1) * B) - 1;
                using var req = new HttpRequestMessage(HttpMethod.Get, assetUrl);
                req.Headers.Range = new RangeHeaderValue(ini, fim);
                using var resp = await http.SendAsync(req, ct);
                if (resp.StatusCode != System.Net.HttpStatusCode.PartialContent) throw new InvalidOperationException("o servidor não mandou só o pedaço");
                var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                if (bytes.Length != fim - ini + 1) throw new InvalidOperationException("pedaço com tamanho errado");
                long total;
                lock (baixado) { baixado[f.Ini] = bytes; feitos += bytes.Length; total = feitos; }
                progress?.Report((total, faltam, total / Math.Max(0.1, relogio.Elapsed.TotalSeconds)));
            }
            finally { sem.Release(); }
        }));

        var porBloco = new Dictionary<int, (byte[] Dados, int Off)>();
        foreach (var (ini, dados) in baixado)
            for (int k = 0; k * B < dados.Length; k++) porBloco[ini + k] = (dados, k * B);
        await using (var o = File.Create(part))
        {
            for (int i = 0; i < n; i++)
            {
                int len = (int)Math.Min(B, m.Tamanho - (long)i * B);
                if (porBloco.TryGetValue(i, out var d)) await o.WriteAsync(d.Dados.AsMemory(d.Off, len), ct);
                else if (origem[i] >= 0) await o.WriteAsync(velho.AsMemory((int)origem[i], len), ct);
                else throw new InvalidOperationException("faltou um bloco");
            }
        }
        await using (var f = File.OpenRead(part))
            if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(f, ct), m.Sha))
                throw new InvalidOperationException("o arquivo montado não confere com o da Release");
        return true;
    }

    private static void Procurar(byte[] v, Manifesto m, Dictionary<uint, List<int>> idx, long[] origem)
    {
        int B = m.Bloco;
        if (v.Length < B) return;
        uint a = 0, b = 0;
        for (int k = 0; k < B; k++) { a += v[k]; b += (uint)(B - k) * v[k]; }
        int p = 0;
        while (true)
        {
            uint fraco = (a & 0xffff) | ((b & 0xffff) << 16);
            bool achou = false;
            if (idx.TryGetValue(fraco, out var lista))
            {
                ulong forte = 0; bool calc = false;
                foreach (var i in lista)
                {
                    if (origem[i] >= 0) continue;
                    if (!calc) { forte = BitConverter.ToUInt64(SHA256.HashData(v.AsSpan(p, B)), 0); calc = true; }
                    if (forte == m.Forte[i]) { origem[i] = p; achou = true; }
                }
            }
            if (achou)
            {   // pula o bloco achado e recomeça a soma
                p += B;
                if (p + B > v.Length) break;
                a = 0; b = 0;
                for (int k = 0; k < B; k++) { a += v[p + k]; b += (uint)(B - k) * v[p + k]; }
                continue;
            }
            if (p + B >= v.Length) break;
            byte sai = v[p], entra = v[p + B];
            a = a - sai + entra;
            b = b - (uint)B * sai + a;
            p++;
        }
    }

    private static Manifesto? Ler(byte[] d)
    {
        if (d.Length < 53 || d[0] != 'T' || d[1] != 'I' || d[2] != 'Z' || d[3] != 'S' || d[4] != '1') return null;
        int B = BitConverter.ToInt32(d, 5);
        long tam = BitConverter.ToInt64(d, 9);
        var sha = d[17..49];
        int n = BitConverter.ToInt32(d, 49);
        if (B <= 0 || n != (int)((tam + B - 1) / B) || d.Length != 53 + n * 12) return null;
        var fr = new uint[n]; var fo = new ulong[n];
        for (int i = 0; i < n; i++) { fr[i] = BitConverter.ToUInt32(d, 53 + i * 12); fo[i] = BitConverter.ToUInt64(d, 57 + i * 12); }
        return new Manifesto(B, tam, sha, fr, fo);
    }
}
