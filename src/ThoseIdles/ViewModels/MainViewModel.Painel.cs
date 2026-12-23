using System.Windows.Media;
using ThoseIdles.Services;

namespace ThoseIdles.ViewModels;

/// <summary>Uma série de um gráfico de linhas do painel: a conta, a cor fixa dela e as amostras (a última = agora).</summary>
public sealed record SerieGrafico(string Nome, Brush Cor, IReadOnlyList<double> Valores);

/// <summary>Uma linha do feed "Atividade" do painel.</summary>
public sealed record AtividadeItem(string Hora, string Conta, Brush Cor, string Texto, string Detalhe, bool Destaque);

/// <summary>
/// O painel (dashboard): somas de todas as contas (XP/h, ouro/h, abates/h, shinies, RAM) com o histórico de cada uma,
/// os gráficos por conta e o feed de atividade. Atualizado pelo relógio de 5 s da ilha; as somas entram no histórico
/// a cada 30 s (mesmo ritmo dos mini-gráficos das contas).
/// </summary>
public sealed partial class MainViewModel
{
    private readonly List<double> _histTotXp = new(), _histTotOuro = new(), _histTotAbates = new(), _histRam = new();
    private DateTime _ultimaAmostraTotal = DateTime.MinValue;

    public string TotalXpHoraTexto { get; private set; } = "—";
    public string TotalOuroHoraTexto { get; private set; } = "—";
    public string TotalAbatesHoraTexto { get; private set; } = "—";
    public string ShiniesSessaoTexto { get; private set; } = "0";
    public string ShiniesSessaoDetalhe { get; private set; } = "";
    public string RamTotalTexto { get; private set; } = "—";
    public string CpuTexto { get; private set; } = "";
    public string HojeTexto { get; private set; } = "";
    public string ContasAtivasTexto { get; private set; } = "";
    /// <summary>Barra de cima: "3/4 conectadas" (jogando ou no -RAM).</summary>
    public string ConectadasTexto { get; private set; } = "";
    public bool TodasConectadas { get; private set; }

    public IReadOnlyList<double> HistTotalXp { get; private set; } = Array.Empty<double>();
    public IReadOnlyList<double> HistTotalOuro { get; private set; } = Array.Empty<double>();
    public IReadOnlyList<double> HistTotalAbates { get; private set; } = Array.Empty<double>();
    public IReadOnlyList<double> HistRam { get; private set; } = Array.Empty<double>();

    public IReadOnlyList<SerieGrafico> SeriesXp { get; private set; } = Array.Empty<SerieGrafico>();
    public IReadOnlyList<SerieGrafico> SeriesOuro { get; private set; } = Array.Empty<SerieGrafico>();
    public IReadOnlyList<AtividadeItem> Atividades { get; private set; } = Array.Empty<AtividadeItem>();
    public bool SemAtividade => Atividades.Count == 0;

    private void AtualizarPainel()
    {
        var contas = ContasEmUso;
        var abertas = contas.Where(a => a.IsRunning).ToList();
        double xp = abertas.Sum(a => a.XpHora), ouro = abertas.Sum(a => a.OuroHora), abates = abertas.Sum(a => a.AbatesHora);
        TotalXpHoraTexto = abertas.Count == 0 ? "—" : SummaryBuilder.Curto(xp);
        TotalOuroHoraTexto = abertas.Count == 0 ? "—" : SummaryBuilder.Curto(ouro);
        TotalAbatesHoraTexto = abertas.Count == 0 ? "—" : SummaryBuilder.Curto(abates);
        int sv = contas.Sum(a => a.Session.Stats.ShiniesVistos), sc = contas.Sum(a => a.Session.Stats.ShiniesCapturados);
        ShiniesSessaoTexto = sv.ToString();
        ShiniesSessaoDetalhe = sv == 0 ? "nenhum visto nesta sessão" : sc == 1 ? "1 capturado" : $"{sc} capturados";
        RamTotalTexto = UltimaRam > 0 ? MemoryMonitor.Format(UltimaRam) : "—";
        CpuTexto = $"CPU {CpuPercent:0}%";
        var con = abertas.Count(a => a.Estado == "jogando" || a.Estado == "leve");
        ConectadasTexto = $"{con}/{contas.Count} conectadas";
        TodasConectadas = contas.Count > 0 && con == contas.Count;
        ContasAtivasTexto = $"{abertas.Count(a => a.Estado == "jogando" || a.Estado == "leve")} de {contas.Count} contas farmando";

        if (DateTime.UtcNow - _ultimaAmostraTotal >= TimeSpan.FromSeconds(30) && abertas.Count > 0)
        {
            _ultimaAmostraTotal = DateTime.UtcNow;
            Guardar(_histTotXp, xp); Guardar(_histTotOuro, ouro); Guardar(_histTotAbates, abates);
            Guardar(_histRam, UltimaRam / 1048576.0);
            HistTotalXp = _histTotXp.ToArray(); HistTotalOuro = _histTotOuro.ToArray();
            HistTotalAbates = _histTotAbates.ToArray(); HistRam = _histRam.ToArray();
            foreach (var n in new[] { nameof(HistTotalXp), nameof(HistTotalOuro), nameof(HistTotalAbates), nameof(HistRam) }) OnPropertyChanged(n);
        }
        SeriesXp = contas.Select(a => new SerieGrafico(a.DisplayName, a.CorConta, a.HistoricoXp)).ToList();
        SeriesOuro = contas.Select(a => new SerieGrafico(a.DisplayName, a.CorConta, a.HistoricoOuro)).ToList();

        // Só monta o feed e o "hoje" com o painel na tela (o Build percorre tudo).
        if (MostrarResumoCompacto)
        {
            try
            {
                var snap = SummaryBuilder.Build(Accounts.Select(a => a.Session), DailyTotals.Instance, VisibleAccounts);
                HojeTexto = $"Hoje: {snap.Hoje.Xp} XP · {snap.Hoje.Ouro} ouro · {snap.Hoje.Abates} abates · {snap.Hoje.Capturas} capturas";
                var cor = contas.GroupBy(a => a.DisplayName).ToDictionary(g => g.Key, g => g.First().CorConta);
                Brush CorDe(string conta) => cor.TryGetValue(conta, out var b) ? b : Brushes.Gray;
                Atividades = snap.Shinies.Select(x => (Item: new AtividadeItem(x.Hora, x.Conta, CorDe(x.Conta), $"✨ {x.Nome}", x.Resultado, true), x.Em))
                    .Concat(snap.Capturas.Select(c => (Item: new AtividadeItem(c.Hora, c.Conta, CorDe(c.Conta), c.Nome, c.Detalhe, false), c.Em)))
                    .OrderByDescending(x => x.Em).Take(14).Select(x => x.Item).ToList();
            }
            catch (Exception ex) { LoggingService.Log.Info($"Painel: {ex.Message}"); }
        }

        foreach (var n in new[] { nameof(TotalXpHoraTexto), nameof(TotalOuroHoraTexto), nameof(TotalAbatesHoraTexto), nameof(ShiniesSessaoTexto),
                     nameof(ShiniesSessaoDetalhe), nameof(RamTotalTexto), nameof(CpuTexto), nameof(HojeTexto), nameof(ContasAtivasTexto), nameof(ConectadasTexto), nameof(TodasConectadas),
                     nameof(SeriesXp), nameof(SeriesOuro), nameof(Atividades), nameof(SemAtividade) })
            OnPropertyChanged(n);
    }

    private static void Guardar(List<double> h, double v) { h.Add(v); if (h.Count > 40) h.RemoveAt(0); }
}

