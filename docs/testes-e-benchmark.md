# Testes e benchmark

[← Voltar ao README](../README.md)

## Testes

### Autoteste automático (WebView2 real, sem tocar nas suas contas)

```bash
powershell -ExecutionPolicy Bypass -File tests/run-selftest.ps1
```

O autoteste usa uma pasta de dados temporária e uma página local que imita o jogo (HTTP + WebSocket em
`localhost`). Ele roda o app duas vezes e verifica processos órfãos entre as execuções. Para testar o
`.exe` publicado: `-Exe publish\win-x64\ThoseIdles.exe`.

A tabela abaixo é o registro da execução de 15/10/2026 (Windows 10 22H2, WebView2 Runtime 155), de uma versão anterior à
interface 4.x. Os testes de extensão usam uma extensão de teste com o mesmo
formato da /hunt (content script em `world: MAIN`, `document_start`), só que para `localhost`:

| Teste | Resultado |
|---|---|
| Política de navegação (8 URLs) + remoção de query string do log | OK |
| 4 contas abrem e chegam a **Conectada** (WebSocket detectado) | OK, em ~1 s |
| Um único processo de navegador compartilhado pelas 4 contas | OK (mesmo `BrowserProcessId`) |
| Cada conta grava localStorage, cookie e IndexedDB | OK |
| Nenhuma conta enxerga dados de outra (JS + `CookieManager`) | OK |
| Perfis em pastas separadas (`WV2Profile_conta1…4`) | OK |
| Reiniciar a conta 3 não recarrega 1, 2 e 4; a 3 mantém os dados | OK |
| Fechar a conta 2 não afeta as outras (timers continuam); ela reabre logada | OK |
| Limpar dados da conta 4 apaga só a conta 4 | OK |
| Modo "uma conta": as 3 miniaturas seguem com timers a 10/s, `visible`, WebSocket aberto | OK (50/50 ticks em 5 s) |
| Janela **minimizada**: as 4 contas seguem com timers a 10/s e WebSocket aberto | OK (50/50 ticks em 5 s) |
| Divisórias: cada conta muda de tamanho de forma independente, sem recarregar | OK (ex.: 409×495, 957×495, 957×253, 409×253) |
| Divisória do modo "uma conta" | OK |
| Zoom por conta independente (conta 2 a 150%, as outras inalteradas) | OK |
| Botões −/+ de zoom ajustam só a conta e salvam | OK |
| Live: canal da Twitch clicado no jogo abre na conta, em segundo plano, sem tirar o jogo da tela | OK |
| Live: mesmo perfil da conta, muda, padrão 160p | OK |
| Live: memória separada da do jogo (renderer próprio) | OK |
| Live escondida fica `hidden` e continua rodando (timers a 10/s) | OK |
| Live: mostrar, esconder (sem recarregar) e fechar (esquece o canal) | OK |
| Live: reabrir pelo canal guardado | OK |
| Várias lives acumuladas na mesma conta (todas `hidden` e rodando; fechar uma não afeta as outras) | OK |
| Recarga das lives (página nova, continuam escondidas, jogo intacto) | OK |
| Modo econômico: fecha a página e conecta com o mesmo `hello` do navegador (0 renderers da conta) | OK |
| Modo econômico: `ping` periódico; token renovado guardado criptografado (nada em texto no `settings.json`) | OK |
| Modo econômico: 4001 e recusa na entrada param sem reconectar | OK |
| Modo econômico: "Abrir o jogo" volta logado com o token renovado | OK |
| Extensão: manifesto real da /hunt aceito; 5 manifestos perigosos recusados | OK |
| Extensão carregada em cada perfil, antes do script da página | OK |
| Desligar a extensão só na conta 2: some só nela, 1/3/4 não recarregam | OK |
| Desligar/ligar no app recria o ambiente e mantém as sessões | OK (~2 s) |
| Memória atribuída por conta (renderers distintos) | OK |
| Nenhum `msedgewebview2.exe` órfão depois de fechar | OK |
| Reabrir o app: contas 1–3 mantêm a sessão, a 4 continua limpa | OK |
| Reabrir o app: extensão continua ativa nas 4 | OK |
| Reabrir o app: divisórias e zoom de cada conta continuam iguais | OK |
| Reabrir o app: as lives guardadas da conta voltam, mudas e em segundo plano | OK |
| Reabrir o app: conta em modo econômico volta conectada, sem página | OK |

**Teste on-line da extensão real** (baixa a /hunt da loja e abre o pokeidle.io de verdade, sem login):

```bash
src\ThoseIdles\bin\Debug\net10.0-windows\ThoseIdles.exe --data-root %TEMP%\pim-hunt --selftest-hunt %TEMP%\pim-hunt\hunt.json
```

Resultado: v1.0.2 baixada, com hash SHA-256 conferido e manifesto validado. A verificação de
atualização respondeu "noupdate" para a versão instalada. Com a extensão ligada, o hook está ativo
nas 4 contas (`WebSocket = WebSocketObservado`), sem processos extras.

### Teste manual com as contas reais (só você pode fazer)

1. Abra o app. Em cada painel, entre com uma conta diferente.
2. Confirme que cada painel mostra **Conectada** e o nick certo.
3. Feche o app e abra de novo: as 4 devem voltar logadas.
4. Reinicie a conta 2 (↻): as outras não podem recarregar.
5. Use "Uma conta" e, depois de alguns minutos, confira se as miniaturas seguiram progredindo.

## Benchmark: Chrome × ThoseIdles

### Como medir com as suas contas (o benchmark que importa)

As duas medições devem ser feitas nas mesmas condições: as 4 contas logadas e jogando, o mesmo tempo
de execução, e nenhum outro programa pesado mudando entre uma e outra.

**Cenário A — seus 4 Chromes:** abra as 4 contas como você faz hoje, espere estabilizar e rode:

```bash
publish/membench/MemBench.exe sample --target chrome --duration 1800 --interval 10 --label A-chrome --out A.csv
```

> `--target chrome` soma **todos** os `chrome.exe`. Feche as outras janelas/abas do Chrome antes, ou
> elas entram na conta.

**Cenário B — o app:** feche o Chrome, abra o ThoseIdles com as 4 contas e rode:

```bash
publish/membench/MemBench.exe sample --target app --duration 1800 --interval 10 --label B-app --out B.csv
```

**Comparar:**

```bash
publish/membench/MemBench.exe compare A.csv B.csv
```

Leia a linha **"privada em RAM — 2ª metade"**: é a memória que o Gerenciador de Tarefas mostra,
medida depois do aquecimento. O MemBench soma **todos** os processos auxiliares (renderers, GPU, rede,
crashpad), nunca só o processo principal. Para tempo de inicialização, `MemBench launch` mede até a
carga estabilizar, e o app grava a linha do tempo exata por conta em `benchmark\startup-*.csv`.

### Medição feita no ambiente de desenvolvimento (sem login)

Gerada por `tools/benchmark.ps1`, com perfis **temporários** (não usa o seu Chrome nem as suas contas),
4 sessões por cenário, 60 s de amostragem a cada 5 s, no mesmo PC (16 GB, Windows 10 22H2, Chrome do
dia, WebView2 155). Os CSVs brutos estão em `benchmark-results/`. Valores = **memória privada em RAM,
média da 2ª metade**, somando todos os processos do cenário.

**1) Sobrecarga da arquitetura: mesma página neutra (`https://example.com`) nas 4 sessões**

| Cenário | Processos | Privada em RAM | Commit privado | B economiza |
|---|---|---|---|---|
| A1: 4 Chromes independentes (`--user-data-dir` cada) | 36 | 628 MB | 1138 MB | **−66%** (−416 MB) |
| A2: 1 Chrome com 4 perfis | 14–30 | 329 MB | 636 MB | **−35%** (−116 MB) |
| **B: ThoseIdles** | **10** | **213 MB** | **320 MB** | — |

Isso mede o que a arquitetura de fato muda: processos de navegador, GPU e rede, extensões internas e
o anfitrião. Com 4 Chromes independentes, a economia é de ~400 MB. Contra perfis no mesmo Chrome, que
já compartilham o navegador, sobra ~120 MB (sem extensões internas, sem processos de serviço do Chrome).

**2) Página real do jogo (`/app`, deslogado → tela de login)**

| Cenário | Processos | Privada em RAM (média) | 2ª metade | CPU |
|---|---|---|---|---|
| A1 | 38 | 1142 MB | 1068 MB | 1,0% |
| A2 | 23 | 1239 MB | 1169 MB | 0,7% |
| B | 15 | 1191 MB | 1241 MB | 3,8% |

**Este teste não permite concluir nada sobre contas logadas.** Na tela de login, a memória é dominada
pelo widget do Cloudflare Turnstile, que cresce enquanto é renderizado. O Chrome congela janelas
encobertas (CPU 0,7%, crescimento parado), enquanto o app mantém as 4 contas renderizando (que é o
requisito) e o crescimento continua. O jogo remove o Turnstile após o login, então esse efeito não
existe na sessão real.

**3) Tempo até a carga estabilizar** (MemBench: processos constantes e memória variando < 2%/s por 5 s):
A1 7,5 s · A2 8,6 s · **B 14,6 s** na página do jogo; A1 7,5 s · A2 4,4 s · B 13,7 s na página neutra.
O app inicializa mais devagar que um Chrome já instalado (o .NET, a janela WPF e o ambiente WebView2
sobem do zero), mas a linha do tempo interna mostra janela pronta em ~1,7 s e cada conta carregada
~0,9 s depois de aberta (página local).

**Conclusão honesta:** o ganho garantido pela arquitetura é a sobrecarga fixa: ~400 MB contra 4 Chromes
independentes, ~120 MB contra 4 perfis no mesmo Chrome. O que cada conta do jogo consome em JavaScript
é praticamente igual nos dois (mesmo motor Chromium/V8). Os ~40% de RAM que você vê hoje no Chrome
provavelmente incluem outras abas, extensões e o histórico de horas de uso. **O número que vale é o seu
benchmark com as contas logadas** (procedimento acima), que eu não tenho como executar.

Também medido: o `.exe` single-file **comprimido** fazia o processo do app subir de ~34 MB para ~98 MB
(assemblies descompactados em memória). Por isso a publicação é sem compressão (127 MB em disco).

