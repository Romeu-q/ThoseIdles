using System.Text.Json;
using ThoseIdles.Services;

namespace ThoseIdles.Mobile;

/// Uma conta guardada no celular: a sessão do jogo (nick, token, id do aparelho) e as opções.
public sealed class ContaMobile
{
    public int Slot { get; set; }
    public string? Nick { get; set; }
    public string? Token { get; set; }
    public string? DeviceId { get; set; }
    /// "sessao" do localStorage do jogo, inteira (devolvida à página ao abrir a conta).
    public string? SessaoJson { get; set; }
    /// Fica caçando no modo econômico quando não está na tela.
    public bool CacarEmSegundoPlano { get; set; } = true;
    public AccountSettings Opcoes { get; set; } = new();

    public bool Logada => !string.IsNullOrEmpty(Nick) && !string.IsNullOrEmpty(Token);
    public EconomySession? Sessao => Logada ? new EconomySession(Nick!, Token!, DeviceId) : null;
}

/// Guarda as contas na pasta privada do app (só o ThoseIdles lê).
public static class ContaStore
{
    public const int MaxContas = 4;
    private static readonly object Gate = new();
    private static List<ContaMobile>? _contas;
    private static string Arquivo => Path.Combine(AppPaths.Root, "contas.json");

    public static string UserAgent { get; set; } = "";
    public static int ContaNaTela { get; set; } = 1;

    public static List<ContaMobile> Todas
    {
        get
        {
            lock (Gate)
            {
                if (_contas is null)
                {
                    try { _contas = File.Exists(Arquivo) ? JsonSerializer.Deserialize<List<ContaMobile>>(File.ReadAllText(Arquivo)) : null; }
                    catch { _contas = null; }
                    _contas ??= new List<ContaMobile>();
                    for (var s = 1; s <= MaxContas; s++)
                        if (!_contas.Any(c => c.Slot == s)) _contas.Add(new ContaMobile { Slot = s, Opcoes = new AccountSettings { Slot = s } });
                    _contas = _contas.OrderBy(c => c.Slot).ToList();
                }
                return _contas;
            }
        }
    }

    public static ContaMobile Get(int slot) => Todas.First(c => c.Slot == slot);

    public static void Salvar()
    {
        lock (Gate)
        {
            if (_contas is null) return;
            var tmp = Arquivo + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_contas));
            File.Move(tmp, Arquivo, true);
        }
    }
}
