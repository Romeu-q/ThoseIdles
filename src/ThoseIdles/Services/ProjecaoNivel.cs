namespace ThoseIdles.Services;

/// <summary>
/// Quando o Pokémon em campo sobe de nível, com o ritmo REAL dele: o XP/h vem dos abates ("xpPokemon" de cada um, já
/// com VIP, boosts, evento, guild, Kick, Atrasados… aplicados pelo servidor), então a conta é a do bônus que está valendo agora.
/// A curva de XP é a do jogo (shared/boost-atrasados.mjs: XP total do nível L = 50/3 × (L³ − 6L² + 17L − 12)); ela só é usada
/// para projetar além do próximo nível se bater com o que o servidor manda para este Pokémon (xpNivel / xpProximo).
/// </summary>
public static class ProjecaoNivel
{
    /// <summary>XP total para chegar ao nível L (curva do jogo).</summary>
    public static double XpTotal(double l) => l <= 1 ? 0 : Math.Round(50.0 / 3 * (l * l * l - 6 * l * l + 17 * l - 12));

    /// <summary>O nível que corresponde a um XP total (o maior L com XpTotal(L) ≤ xp).</summary>
    public static long NivelDoXp(double xp)
    {
        long lo = 1, hi = 2;
        while (XpTotal(hi) <= xp && hi < 10_000_000) hi *= 2;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (XpTotal(mid) <= xp) lo = mid; else hi = mid;
        }
        return lo;
    }

    /// <summary>O nível com a fração já andada dentro dele (ex.: 734,62).</summary>
    public static double NivelFracionario(double xp)
    {
        var l = NivelDoXp(xp);
        return l + (xp - XpTotal(l)) / Math.Max(1, XpTotal(l + 1) - XpTotal(l));
    }

    /// <summary>
    /// Quanto tempo até o Pokémon chegar ao nível <paramref name="alvo"/> no ritmo atual (null se não há ritmo medido, se a
    /// curva do jogo não bate com o que o servidor manda para ele, ou se ele já passou do alvo).
    /// </summary>
    /// <summary>Horas → TimeSpan sem estourar (ritmo quase zero dá prazos absurdos: limita a ~100 anos).</summary>
    private static TimeSpan Horas(double h) => TimeSpan.FromHours(double.IsFinite(h) ? Math.Clamp(h, 0, 876_000) : 876_000);

    public static TimeSpan? AteNivel(PokemonInfo p, double? xpPorHora, long alvo)
    {
        if (alvo <= p.Level || p.Xp is not { } xp || p.XpNivel is not { } piso || p.XpProximo is not { } teto) return null;
        if (xpPorHora is not { } r || r <= 0) return null;
        if (alvo == p.Level + 1) return Horas(Math.Max(0, teto - xp) / r);
        var curvaOk = Math.Abs(XpTotal(p.Level) - piso) <= Math.Max(2, piso * 0.002) && Math.Abs(XpTotal(p.Level + 1) - teto) <= Math.Max(2, teto * 0.002);
        return curvaOk ? Horas(Math.Max(0, XpTotal(alvo) - xp) / r) : null;
    }

    public sealed record Marco(long Nivel, TimeSpan Em);

    public sealed record Resultado(
        double Pct,               // dentro do nível atual (0–1)
        long Falta,               // XP que falta para o próximo nível
        double? XpPorHora,        // ritmo real (null = ainda medindo)
        TimeSpan? ProximoEm,      // quando sobe o próximo nível
        IReadOnlyList<Marco> Marcos,
        double? NiveisPorHora,
        long? NivelEm24h,
        string? AvisoBonus);      // um bônus acaba antes do próximo marco

    /// <summary>Calcula a projeção (null se o servidor não mandou o XP do Pokémon).</summary>
    public static Resultado? Calcular(PokemonInfo p, double? xpPorHora, IReadOnlyList<AccountGameState.BonusAtivo>? bonus = null)
    {
        if (p.Xp is not { } xp || p.XpNivel is not { } piso || p.XpProximo is not { } teto || teto <= piso) return null;
        var faixa = teto - piso;
        var dentro = Math.Clamp(xp - piso, 0, faixa);
        var falta = faixa - dentro;
        var pct = (double)dentro / faixa;
        if (xpPorHora is not { } r || r <= 0) return new Resultado(pct, falta, null, null, Array.Empty<Marco>(), null, null, null);

        TimeSpan Ate(double xpAlvo) => Horas(Math.Max(0, xpAlvo - xp) / r);
        var proximo = Horas(falta / r);

        // A curva do jogo vale para este Pokémon? (o servidor é a fonte; se não bater, só o próximo nível é projetado)
        var curvaOk = Math.Abs(XpTotal(p.Level) - piso) <= Math.Max(2, piso * 0.002) && Math.Abs(XpTotal(p.Level + 1) - teto) <= Math.Max(2, teto * 0.002);
        var marcos = new List<Marco>();
        double? niveisH = null;
        long? em24h = null;
        if (curvaOk)
        {
            var mais10 = p.Level + 10;
            var centena = (p.Level / 100 + 1) * 100;
            var milhar = (p.Level / 1000 + 1) * 1000;
            foreach (var alvo in new[] { mais10, centena, milhar }.Distinct().Where(n => n > p.Level + 1).OrderBy(n => n))
                marcos.Add(new Marco(alvo, Ate(XpTotal(alvo))));
            em24h = NivelDoXp(xp + r * 24);
            niveisH = NivelFracionario(xp + r) - NivelFracionario(xp);
        }

        // Um bônus com prazo acaba antes do próximo marco: depois dele o ritmo cai e a previsão atrasa.
        string? aviso = null;
        var horizonte = marcos.Count > 0 ? marcos[0].Em : proximo;
        if (bonus?.Where(b => b.Resta is { } t && t < horizonte).OrderBy(b => b.Resta).FirstOrDefault() is { } acaba)
            aviso = $"{acaba.Nome} acaba em {SummaryBuilder.Prazo(acaba.Resta!.Value)}: depois disso o ritmo cai";

        return new Resultado(pct, falta, r, proximo, marcos, niveisH, em24h, aviso);
    }
}
