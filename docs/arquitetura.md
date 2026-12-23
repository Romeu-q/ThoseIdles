# Arquitetura, segurança e código

[← Voltar ao README](../README.md)

## Arquitetura e por que ela economiza memória

```
ThoseIdles.exe (WPF, MVVM)
└── 1 CoreWebView2Environment  (pasta de dados única)
    ├── msedgewebview2.exe  navegador     ┐
    ├── msedgewebview2.exe  GPU           │ compartilhados pelas 4 contas
    ├── msedgewebview2.exe  rede/storage  │ (1 cópia de cada)
    ├── msedgewebview2.exe  crashpad      ┘
    ├── perfil "conta1" ── renderer(s) da conta 1   ┐
    ├── perfil "conta2" ── renderer(s) da conta 2   │ isolados: cookies, Local Storage,
    ├── perfil "conta3" ── renderer(s) da conta 3   │ IndexedDB, cache e service workers
    └── perfil "conta4" ── renderer(s) da conta 4   ┘ em pastas separadas
```

**Um ambiente com quatro perfis nomeados** (`CoreWebView2ControllerOptions.ProfileName`). Esta é a
decisão central:

| Opção | Processos de navegador/GPU/rede | Isolamento de sessão | Custo |
|---|---|---|---|
| 4 Chromes com `--user-data-dir` próprio | 4 árvores completas | sim | alto |
| 4 ambientes WebView2 (4 pastas de dados) | 4 árvores completas | sim | ≈ igual ao anterior |
| 4 WebView2 no mesmo ambiente **sem** perfil | 1 árvore | **não** (sessão compartilhada) | inaceitável |
| **1 ambiente + 4 perfis (escolhida)** | **1 árvore** | **sim** | **menor** |

- Perfis diferentes **nunca** compartilham renderer: o Chromium separa as *StoragePartitions* por
  perfil. Compartilhar processos aqui não significa compartilhar sessão; o autoteste comprova isso.
- O nome do perfil vem do slot (`conta1`…`conta4`), não do nome exibido. **Renomear não muda a sessão.**
- No disco: `%LOCALAPPDATA%\ThoseIdles\WebView2\EBWebView\WV2Profile_conta1` … `_conta4`.

**Outras economias aplicadas** (nenhuma desliga GPU, JavaScript, armazenamento ou rede):

- O WebView2 não carrega as extensões internas que o Chrome sobe por perfil. No benchmark, o
  Chrome de teste com 4 perfis abriu 8 renderers de extensão.
- Sem sincronização de conta Google, sem autofill/salvamento de senha
  (`IsPasswordAutosaveEnabled=false`, `IsGeneralAutofillEnabled=false`). Extensões ficam desligadas
  no ambiente, a menos que você ative a /hunt.
- A interface WPF é renderizada por software (configurável), então o processo do app não carrega
  Direct3D. Os jogos continuam usando a GPU normalmente, no processo de GPU do WebView2.
- GC de estação sem thread concorrente no processo do app.
- O monitor de conexão usa `Network.enable` com buffers de resposta **zerados**
  (`maxTotalBufferSize: 0`), para o DevTools não reter corpos de resposta.
- Ao fechar ou reiniciar uma conta, o controller é descartado (`WebView2.Dispose()`) e o renderer
  dela termina. Os eventos são desinscritos antes do descarte.
- Um Job Object (`KILL_ON_JOB_CLOSE`) garante que nenhum `msedgewebview2.exe` fique órfão, mesmo
  se o app for finalizado à força.
- **Opcional e desligado por padrão:** `MemoryUsageTargetLevel.Low` nas miniaturas. Ele não pausa
  scripts, mas pode descartar caches. Meça antes de deixar ligado.

**Rejeitado de propósito:** desligar o isolamento de sites (`--disable-site-isolation-trials`)
pouparia alguns renderers de iframes de terceiros, mas enfraquece a segurança. Limitar o heap do V8
(`--js-flags=--max-old-space-size`) pode derrubar o jogo. Ocultar ou suspender contas fora de vista
viola o requisito de execução contínua.

## As 4 contas continuam rodando

Sem configuração, o Chromium desacelera páginas "ocultas": timers limitados a 1/s, depois 1/min após
5 minutos (*intensive wake-up throttling*), renderer com prioridade baixa e janelas cobertas tratadas
como ocultas. O app impede isso de duas formas:

1. **Os painéis nunca são ocultados nem tirados da árvore visual.** O modo "uma conta" só muda
   retângulos: a conta escolhida fica grande e as outras três viram **miniaturas vivas** à direita,
   com zoom reduzido para manter o layout desktop da página.
2. **Flags do ambiente** (`ProfileManager.BrowserArguments`):
   `--disable-background-timer-throttling --disable-backgrounding-occluded-windows
   --disable-renderer-backgrounding --disable-features=CalculateNativeWinOcclusion,IntensiveWakeUpThrottling`.

O app não usa `TrySuspendAsync`, não descarta abas e não congela timers.

**Ultra economia (ligada por padrão):** uma conta fora da tela por 2 minutos passa sozinha para o modo econômico, em que o
servidor continua a caçada sem a página aberta, e volta ao jogo quando você a mostra.

## Indicador de estado

O app **não** marca "Conectada" só porque a página abriu. O jogo usa um WebSocket em
`wss://pokeidle.io`, e o app observa (somente leitura, via DevTools Protocol) os eventos de criação,
handshake e fechamento desse socket. O conteúdo das mensagens não é lido.

| Estado | Significado |
|---|---|
| Carregando | navegação em andamento |
| Sem conexão do jogo | página aberta, nenhum WebSocket do jogo aberto (ex.: tela de login) |
| **Conectada** | WebSocket do servidor do jogo aberto (handshake HTTP 101 confirmado) |
| Reconectando | estava conectada e o socket caiu; o próprio jogo tenta reconectar |
| Offline | o Windows está sem rede |
| Erro | falha de carregamento, processo da página travou ou caiu (com nova tentativa automática) |
| Fechada | instância encerrada pelo usuário |

Se o monitor for desligado nas configurações, o estado após carregar passa a ser "Carregada", sem
confirmação de conexão.

## Recuperação de falhas

- **Falha ao carregar / site fora do ar (HTTP 5xx, rede):** novas tentativas com espera crescente
  (5 s, 15 s, 30 s, 1 min, 2 min, 5 min…), só naquela conta. HTTP 4xx (ex.: desafio ou bloqueio do
  Cloudflare, 429) **não** entra em loop; o botão "Tentar agora" fica na faixa da conta.
- **Renderer caiu:** recarrega só aquela conta.
- **Renderer travado:** espera 30 s e testa com um script trivial; se continuar travado, reinicia só
  aquela instância.
- **Processo do navegador caiu:** recria o ambiente e reabre as contas que estavam abertas.
- **Rede do Windows voltou:** contas em erro tentam de novo na hora.
- O app nunca tenta logar sozinho e nunca guarda senha. O login é o que o próprio site guardou no
  perfil (cookies/Local Storage).

## Segurança

- A página do jogo só conversa com o app por mensagens de texto com formato conhecido (`IsWebMessageEnabled`, usado pelo Hub e
  pelo Painel), e a origem é conferida. Nenhum objeto do app é exposto à página (`AreHostObjectsAllowed=false`). As páginas de
  login e das lives não têm esse canal.
- Navegação do frame principal validada (`NavigationPolicy`): só HTTPS, só hosts permitidos
  (`pokeidle.io` e os provedores de login Google/Discord/Twitch). Redirecionamentos de servidor iniciados
  num host permitido são aceitos. Links externos clicados pelo jogador abrem no navegador padrão
  (só http/https). Esquemas externos (`mailto:`, apps) são bloqueados.
- Pop-ups (`window.open`) nunca viram janelas dentro do app. Vão para o navegador padrão, com limite
  de frequência.
- Permissões (câmera, microfone, localização, notificações, área de transferência…) são **negadas**.
  Downloads são bloqueados.
- DevTools só com "Modo desenvolvedor" ligado. **Sem porta de depuração remota.**
- Logs: toda URL perde query string e fragmento (`?sessao=…`, tokens de OAuth). Cookies, cabeçalhos e
  corpos nunca são registrados. Rotação em 1 MB × 4 arquivos.
- Limpar dados de uma conta usa `CoreWebView2Profile.ClearBrowsingDataAsync()` **naquele perfil**.
  Antes, a página vai para `about:blank`, para o jogo em memória não regravar o token.
- Uma instância por pasta de dados (mutex) e `ExclusiveUserDataFolderAccess=true`.

## Estrutura do código

```
src/ThoseIdles/
  App.xaml(.cs)                 composição, argumentos, exceções globais, instância única
  MainWindow.xaml(.cs)          barra superior, configurações, layout das 4 contas
  Views/AccountPanel.xaml       painel de uma conta (cabeçalho, faixa de estado, WebView2)
  Views/SessionLayoutPanel.cs   grade 2x2 / foco + miniaturas (nunca oculta um painel)
  ViewModels/MainViewModel.cs   estado e comandos da janela, configurações
  ViewModels/AccountViewModel.cs estado e comandos de uma conta
  Services/ProfileManager.cs    ambiente WebView2 único, perfis conta1..4, flags
  Services/BrowserSession.cs    ciclo de vida de uma conta, estado, recuperação, segurança
  Services/BrowserSession.Live.cs  live da Twitch da conta (mesmo perfil, segundo plano, mudo, 160p)
  Services/BrowserSessionManager.cs  abrir/fechar todas, queda do navegador, rede, encerramento
  Services/NavigationPolicy.cs  validação de URLs
  Services/HuntExtensionService.cs  download, validação e versões da extensão /hunt
  Services/MemoryMonitor.cs     memória por processo e por conta
  Services/BenchmarkService.cs  linha do tempo de inicialização e CSVs
  Services/SettingsService.cs   settings.json (escrita atômica)
  Services/LoggingService.cs    log com rotação e remoção de query strings
  Services/ProcessJob.cs        Job Object contra processos órfãos
  SelfTest/                     autoteste de ponta a ponta
src/Shared/                     leitura de memória e árvore de processos (app + MemBench)
tools/MemBench/                 ferramenta de benchmark (CSV, comparação)
tools/benchmark.ps1             benchmark automático com perfis temporários (A1, A2, B)
tools/make_icon.py              gera o ícone (pokébola) em src/ThoseIdles/Assets/pokeball.ico
tests/run-selftest.ps1          autoteste em duas fases
```

## Limitações conhecidas

- **Login com Google:** o Google às vezes recusa login dentro de navegadores embutidos ("Este navegador
  ou app pode não ser seguro"). Se acontecer, entre com usuário/e-mail e senha ou com Discord. O app
  **não** falsifica user-agent para contornar isso.
- **Mesma conta em dois lugares:** o jogo derruba a sessão mais antiga ("sessão tomada"). Não deixe a
  mesma conta aberta no Chrome e no app ao mesmo tempo.
- **Tela de login consome memória crescente:** o widget do Turnstile cresce ~2 MB/s por conta enquanto
  fica visível. Isso acontece igualmente no Chrome e é comportamento do site. O jogo remove o widget ao
  entrar (`turnstileDestruir`), então não afeta contas logadas. Não deixe contas paradas na tela de
  login por horas.
- **Memória por conta** = renderers daquela conta (incluindo iframes dela). Navegador, GPU e rede são
  compartilhados e aparecem à parte no detalhamento da barra superior.
- A métrica "privada em RAM" exige Windows 10 21H2+ (`PROCESS_MEMORY_COUNTERS_EX2`). Em versões
  anteriores, o app mostra o commit privado.
- **requestAnimationFrame com a janela minimizada:** neste PC continuou rodando (≈144 quadros/s). Isso
  depende do driver e da versão do Windows; timers e WebSocket, que sustentam o jogo, não dependem disso.
- As flags anti-throttling valem para o ambiente inteiro (todas as contas). Isso é intencional.
- O WebView2 Runtime é atualizado pelo Windows (Evergreen). Consumo e comportamento podem mudar entre
  versões. Rode o benchmark de novo após grandes atualizações.
- O `.exe` single-file não é assinado: o SmartScreen pode avisar na primeira execução. As bibliotecas
  nativas (WebView2Loader, WPF) são extraídas para a pasta temporária do .NET na primeira execução.
- **Ctrl + roda do mouse** para o zoom de uma conta não foi verificado automaticamente. O WebView2 só
  avisa mudanças de zoom feitas pelo usuário, e nenhuma alteração por código simula isso. Quando
  tentei com entrada real, você estava usando o PC, então o teste não rodou. Os botões −/+ do
  cabeçalho fazem o mesmo e estão cobertos pelo autoteste.
- `allowedHosts` só é editável pelo `settings.json`. Se o site adotar outro provedor de login, o primeiro
  salto para ele abre no navegador padrão até o host ser adicionado.

