# Continuar a sessão — ThoseIdles (interface nova "ilha")

Data: 2026-12-20. Nada foi commitado nem publicado (regra: só publicar quando o usuário mandar).
Para compilar no Linux: `dotnet build src/ThoseIdles/ThoseIdles.csproj -p:EnableWindowsTargeting=true` (.NET 10 SDK).
Rodar/ver a tela só no Windows.

## Feito nesta sessão
1. **/hunt e Rotom Sniper automáticas** — baixam e ligam sozinhas na 1ª abertura (`AppSettings.ExtensoesPorPadrao`,
   `App.xaml.cs`, `MainViewModel.BaixarHuntSozinhaAsync`). Desligar depois é respeitado.
2. **Nome da conta = nick do jogador** — `AccountSettings.NomeManual/NomeAutomatico`, `AccountViewModel.AtualizarNick()`
   (chamado a cada 5 s). Renomear à mão fixa o nome; renomear com o campo vazio volta ao nick.
3. **Interface nova** (sem bibliotecas externas, para não gastar RAM):
   - `MainWindow.xaml` reescrita: topo com a **ilha** no centro + 4 ícones (grade, cartões, ferramentas, config);
     doca de baixo com **pílulas** das contas (+ para acrescentar) e CPU/RAM. Barra lateral e faixa de avisos removidas
     (avisos vão para a ilha). Cópia da antiga: não guardada no repo (está no histórico do git).
   - `Views/IlhaDinamica.xaml(.cs)` — pílula que anima a largura, mostra conta/avisos, abre (Popup) com números,
     mini-gráficos e ações; roda do mouse troca de conta.
   - `ViewModels/MainViewModel.Ilha.cs` — troca de conta, atalhos (Ctrl+1..4, Ctrl+Tab, Ctrl+G, Ctrl+K, Ctrl+Espaço,
     Ctrl+,), avisos da ilha, relógio de 5 s, Modo -RAM, cartões, Resumo detalhado, "+".
     1ª abertura passa para "uma conta grande" (`AppSettings.InterfaceIlha`).
   - `Views/CartaoMini.xaml` (cartão -RAM ~300×120), `Views/ResumoCompactoView.xaml` (cartões de todas),
     `Views/Sparkline.cs`, `Views/PontoEstado.cs`.
   - `Views/AccountPanel.xaml` — sem a faixa de botões; cabeçalho só na grade; no modo -RAM mostra o cartão
     (tela mínima do jogo a um clique: `AccountViewModel.JogarLeve`).
   - `Views/ConfiguracoesView.xaml` — Configurações em 4 grupos + Avançado, como página por cima (feita por subagente).

4. **Painel estilo SaaS** (ícone de gráfico no topo): `Views/ResumoCompactoView.xaml` virou dashboard — 5 indicadores
   com mini-gráfico, 2 gráficos de linha por conta com dica ao passar o mouse (`Views/GraficoLinhas.cs`), tabela das
   contas e feed de atividade. Dados em `ViewModels/MainViewModel.Painel.cs`. Cores fixas por conta (paleta validada
   p/ daltonismo no fundo escuro): `AccountViewModel.CoresContas`.
5. Correções do 1º teste no PC: ilha cortava o texto (agora mede a camada visível); rodapé do cartão sem "·" sobrando.
   Testes vão por zip pequeno (framework-dependent, precisa do .NET 10 Desktop Runtime) — o .exe de 159 MB não chega.

6. **Master Prompt (redesign premium)** aplicado por cima:
   - Paleta nova centralizada em `App.xaml` (tokens `Background`, `Surface`, `SurfaceElevated`, `SurfaceHover`,
     `BorderSubtle`, `TextPrimary/Secondary/Muted`, `AccentGold`, `Success`, `Warning`, `Danger`, `Info`, `Twitch`,
     `Kick` + versões `*Soft`). As chaves antigas (`WindowBg`, `PanelBg`, `Text`, `Accent`…) apontam para as cores novas.
     Cores soltas das telas novas trocadas por tokens; as outras páginas tiveram os hex antigos trocados pelos novos.
   - **Barra lateral fina** (só ícones; abre com nomes — `AppSettings.MenuLateralAberto`): Sessão (Painel, Contas,
     Grade/uma grande, Modo -RAM, Resumo detalhado), Ferramentas (Canais, Objetivos, Montador PvP, Gacha, Mercado),
     Sites (Hub, Tracker, Tools), embaixo Como usar, Configurações, Recolher. Item ativo com marca dourada.
   - Topo: selo "x/4 conectadas · RAM" (`ConectadasTexto`, `TodasConectadas`), ilha, menu Ferramentas (Ctrl+K).
   - Estados com nome padrão: Conectada, Carregando…, Aguardando login, Reconectando…, Offline, Erro, Fechada.
   - Tabela do painel: barra de progresso do nível do treinador **só se o jogo mandou o XP** (`ProgressoNivel`).
   - "Reduzir animações" em Configurações → Geral (`AppSettings.ReduzirAnimacoes` → `SessionLayoutPanel.Animar`).
     Ponto de estado não "respira" mais (sem animação contínua). Ilha: 260–300 ms.
   - Autotestes ajustados: resumo detalhado (`ResumoCompacto=false`), tela mínima (`JogarLeve=true`), foto com a
     barra lateral aberta/fechada.

7. **Modo -RAM = cartões** (substitui o resumo detalhado; pedido do usuário, gostou do visual do popup da ilha):
   - `Views/CartaoRam.xaml` — cartão por conta no visual do popup: XP/h e ouro/h com mini-gráfico, barra do nível,
     "Ouro ganho / Autovenda (≈ venda das capturas, `OuroCapturas`) / XP / Abates" da sessão, avisos da conta,
     linhas do `SummaryBuilder` (saldo, pokébolas, cura, bônus, metas), drops da sessão, **drops da Outland
     guardados entre sessões** (`Services/DropsOutlandSalvos.cs` → `drops-outland.json`, botão de zerar),
     ações (Abrir o jogo/-RAM, Tela mínima, Ver grande). **Sem o registro** ("Agora há pouco"): usuário não quer.
   - Barra lateral: um só item "Modo -RAM" (`IrParaModoRamCommand`: liga o -RAM se preciso e mostra os cartões);
     sair pelo botão "Voltar aos jogos" no topo da tela. Cartões com 430 px (4 por linha em 1920).
   - Tela `ModoRamTela` no `MainWindow` (Modo -RAM e "Cartões -RAM" na barra lateral). Conta sozinha no -RAM mostra
     o mesmo cartão no `AccountPanel`. `CartaoMini` apagado. `SummaryView` fica oculto (autoteste ainda o usa).
   - Relógio da interface agora de **1 s** (`MainViewModel.Ilha.cs`); painel (gráficos/feed) segue a cada 5 s;
     amostras dos mini-gráficos a cada 30 s.
   - Zip de teste: `ThoseIdles-teste-ram.zip` (NÃO commitar).

8. **Cartão -RAM enxuto + animações** (pedidos do usuário):
   - Barras estilo shadcn: `Views/BarraShadcn.cs` (trilho com a cor a 20%, indicador cheio, mola ao mudar e elástico
     ao aparecer). `ProgressBar` global do `App.xaml` com o mesmo visual; barras do `CartaoConta`, `EconomyGameView`
     e tabela do painel trocadas.
   - Cartão: barra do treinador e do **Pokémon** (XP do ativo), previsão "Nv X em ~T" do Pokémon embaixo,
     selo **+N% XP** (bônus total, `AtualizarBonus`) e selo de **evento** com tempo restante, chip de pokébolas com
     ícone, drops com **ícone** (`ItemIcones`), detalhes (saldo, cura, bônus, metas) atrás de "Ver detalhes".
   - "Drops da Outland" só com itens exclusivos de lá (`EconomySessionStats.EhDropDaOutland`: Boss Token,
     fragmentos, osso). Peças de TM e tickets ficam fora (confirmar com o usuário).
   - Animações (`Views/Transicoes.cs`): `Entrada` (cascata com mola), `Flutuar` (hover sobe/cresce), `Pular`
     (número pula ao mudar, com `NotifyOnTargetUpdated=True`). Tudo desliga com "Reduzir animações".

9. **Painel = cartões + shadcn + juice** (pedidos do usuário):
   - O Painel agora é a tela de cartões (`ModoRamTela`; `MostrarResumoDetalhado => IsSummaryMode`,
     `MostrarResumoCompacto => false`, a "Visão geral" SaaS fica sem uso). Item "Modo -RAM" saiu da barra lateral;
     o -RAM global segue no menu Ferramentas (Ctrl+K) e por conta no cartão. Topo do Painel: conectadas, XP/h,
     ouro/h e RAM.
   - `Views/GradeCartoes.cs`: colunas pela largura (mín. 340 px), os 4 cabem lado a lado.
   - Bônus de XP completo no cartão: total (treinador/Pokémon) + cada parte (VIP, Evento com tempo, Guild…).
   - **Tudo em shadcn** (dark neutral): tokens em `App.xaml` (`Primary`, `PrimaryForeground`, `Ring` + neutros).
     Estilos globais e telas antigas refeitos por subagente: PrimaryButton branco, BarButton outline, IconButton ghost,
     DangerButton destrutivo suave, CheckBox = Switch, TextBox = Input com anel, ComboBox/menus = popover, ToolTip
     claro, scrollbar 8 px, Slider, Pill = badge. `CartaoConta.Tk(chave, reserva)` pega brushes dos tokens.
   - Zip de teste: `ThoseIdles-teste-shadcn.zip` (NÃO commitar).
   - **Juice** (`Views/Transicoes.cs`, `Views/Confete.cs`): números contam do valor antigo ao novo (`Contar`),
     brilho rápido ao mudar, confete + moldura acesa em shiny, drop raro e nível novo (`AccountViewModel.Celebrar`),
     botões afundam e voltam com mola (`LigarMolaNosBotoes`, em `App.xaml.cs`). Desliga com "Reduzir animações".

10. **Lag, lives e páginas web**:
   - Lag: o "pulo/brilho/contar" só dispara quando o texto muda de verdade (antes, a cada 1 s em todos os números);
     XP/h e Ouro/h só contam (sem brilho); `SummaryBuilder.Build` dos cartões a cada 3 s (números a cada 1 s);
     trilho da `BarraShadcn` em cache.
   - Janela **Lives** (`Views/LivesView.xaml`, barra lateral → Ferramentas → Lives; menu Ctrl+K): por conta, lista
     das lives com Ver, som, fechar; Mostrar/Esconder painel, Fechar todas (canais seguem guardados), Reabrir
     guardadas. Comandos em `AccountViewModel` (VerLive, MutarLive, AlternarPainelLives, FecharTodasLives, ReabrirLives).
   - Páginas web (Mercado PvP, Montador, Gacha): kit `tools/ui-kit/kit-css.html` reescrito em shadcn (subagente) e
     reaplicado com `python3 tools/aplicar_kit_ui.py`.

## A conferir no Windows (não deu para testar aqui)
- Visual geral, animações da ilha, Popup por cima do jogo, atalhos de teclado com o foco dentro do jogo.
- Autotestes (`tests/run-selftest.ps1`): já ajustados, mas não rodados (só Windows).
- Nada commitado. Publicar só quando o usuário mandar.

## Ideias pendentes
- Sniper próprio no lugar da Rotom (decidir: do zero ou estudar a Rotom — licença).
- Publicado como v4.0.0 (release com ThoseIdles.exe + .zsync).

## 11. Vendas do depot + janelas das extensões (última rodada)
- **Vendas do depot**: antes o bloco "Autovenda" mostrava só a ESTIMATIVA das capturas (`OuroCapturas`). Agora mede o
  ouro REAL: `AccountGameState` compara o `gold` de cada "estado" com o ouro local (que já soma abates/boss); a subida
  sem abate fica numa "sobra" por ~2 s (se o abate chegar depois, desconta dela) e vira venda via `AoVender` →
  `EconomySessionStats.SomarVenda` (`OuroVendas`). Welcome (reconexão) zera a base. Ligado em `LigarVendas`
  (BrowserSession.Resumo.cs, nos dois modos). Cartão: "Ouro ganho" = Ouro − OuroCapturas + OuroVendas; "Autovenda" = +OuroVendas.
  Inclui venda manual ao NPC/Market também (é ouro de venda). Não confirmado no jogo real (sem acesso ao pokeidle.io aqui).
- **Janelas quadradas**: `MainWindow.EstilizarTodasAsJanelas()` (chamado no App) põe em TODA janela WPF barra escura
  #0A0A0A, borda #2A2A2A, texto #FAFAFA e cantos arredondados (DWMWA 33 = round, Win11) + fundo do tema. Cockpit da Rotom
  com fundo #0A0A0A. Se a extensão abrir janela NATIVA do WebView2 (chrome.windows.create, sem NewWindowRequested), isso não pega — conferir no PC.
- Nada commitado. Pacote de teste: ThoseIdles-teste-shadcn.zip (não commitar).

## 12. Sessão não zera ao trocar de conta/modo + Resetar sessão
- Antes: o modo leve (EconomyClient.Stats) e a página (`_pageStats`) tinham contadores separados → trocar de modo zerava o Painel.
- Agora: UM contador por conta (`BrowserSession._pageStats`, `Stats => _pageStats`); `StartEconomyClient` faz `eco.Stats = _pageStats`
  (`EconomyClient.Stats` virou get/set). `LigarStats()` liga total do dia/Outland/vendas uma vez por contador.
- `BrowserSession.ResetarSessao()` cria contador novo (total do dia e drops da Outland guardados ficam).
- `MainViewModel.ResetarSessaoCommand` (confirmação) + botão "↺ Resetar sessão" no cabeçalho do Painel (MainWindow.xaml, ModoRamTela).
- `IrParaPainelCommand` agora põe todas as contas abertas no modo leve (EnterEconomyAsync), sem perder os números.

## 13. Lançamento 4.0.0
- Versão 4.0.0 (app + Launcher). Commit 6ef3a4d no branch `claude/v4-shadcn` (pushed). main atualizado (fast-forward) para dfd87bc.
- `gh release create` é bloqueado nesta sessão (HTTP 403: releases não permitidas para este tipo de sessão).
  O .exe (self-contained single-file) e o .zsync foram enviados ao usuário para criar a release v4.0.0 manualmente.
- O .exe (159 MB) não baixava pelo app: enviado ThoseIdles-4.0.0.zip (65 MB, exe + zsync) e também posto no branch órfão
  `arquivos-4.0.0` (só o zip). Depois de criar a release, dá pra apagar esse branch. O zip local não é commitado no main.
- PRÓXIMO LANÇAMENTO: o usuário tem `gh` logado no PC e quer que o Claude suba a release sozinho. Pela nuvem dá 403;
  conectar o PC (Remote Control) e rodar o `gh release create` lá. Ver notas-claude/release-zsync.md do pokeidlebr.

## 14. Mercado PvP: todas as páginas + filtros do RMT do jogo (lançado na 4.0.1)
- Ambiente de nuvem novo "PokeIdle" (pessoal) libera pokeidle.io: deu para ler o cliente (`/app.js`) do jogo.
- Pedido `market.listar` do jogo (app.js ~54220): ordem (recentes|baratos|caros), criterios (até 6: nota, iv, qualidade, potencia,
  nivel, refino, ivHp, ivAtk, ivDef, ivSpAtk, ivSpDef, ivSpd), elementos (tipos em MAIÚSCULAS), tiposUnidos, soShiny, soP5, soMega,
  soLendario, soTmElemental, soTmAoe, semOutland, faixas (nivel/potencia/qualidade/nota/bst/preco/ivX Min|Max, strings), pagina.
  Resposta da vitrine traz `total` e `porPagina` (24).
- App: `ListarMercadoAsync(..., filtrosJson)` monta o pedido com JsonObject e copia só os campos conhecidos (`FiltrosDoMercado`).
  `PaginaWebView.Mercado` ganhou o 5º parâmetro (filtro JSON da mensagem "mercado").
- Página mercado-pvp.html: "Páginas: Todas" (padrão; lê até `total`, teto 300), "Ordenar por" do jogo, "Limpar filtros",
  painel recolhível "Filtros do RMT" (tipos em chips + Tipagens unidas, Mostrar só, Faixas, Critérios de ordem numerados).
  Filtros salvos em localStorage `ti-mercado-filtro`. Filtros locais antigos (preço/nível/tipo/P5) saíram: agora é o servidor que filtra.
- Teste: Playwright com mercado falso (100 ofertas, 24/pág) → leu orb0..4 e gold0..4 (200), filtro enviado no formato do jogo.
  Script: scratchpad teste-mercado.js (serve /jogo/ do pokeidle.io pelo proxy).

## 15. Lançamento 4.0.1
- Commit 90d235e no main. Release v4.0.0 já existe no GitHub (o usuário criou).
- Release v4.0.1: a nuvem não cria (403) e o PC (DESKTOP-6DRRH3F, pasta "Claude") segue "not_available" para cloud.
  Zip (exe + zsync) no branch órfão `arquivos-4.0.1` para o usuário baixar e anexar. `arquivos-4.0.0` pode ser apagado.
- Para o Claude subir sozinho no futuro: o app Claude no PC precisa servir uma pasta que a nuvem aceite (atualizar o app; pasta fora de oculta/~).

## 16. Botão "Atualizar app" (lançado na 4.0.2; zip no branch arquivos-4.0.2)
- Barra lateral, logo acima de "Configurações" (ícone E896, dica = versão atual). `AtualizarAppCommand` (MainViewModel.cs):
  procura a versão nova (AppUpdateService.CheckAsync) e, se houver, já baixa/instala/reabre (`AtualizarAgoraAsync`, o mesmo do
  "Atualizar agora" da faixa, que virou método). Sem versão nova: avisa "já está atualizado".

## 17. Garimpador P5 (lançado na 4.1.0)
- Mercado PvP (mercado-pvp.html): painel "Garimpador P5" (Ligado, Nota mín. [padrão 4,0], Qualidade mín., Poder PvP mín. opcional).
  A cada 30 s lê a pág. 0 de gemas e coins com `ordem:recentes, soP5:true, notaMin, qualidadeMin` (filtrado pelo servidor);
  calcula o Poder PvP com `avaliar()` e avisa os anúncios NOVOS (1ª olhada só marca os existentes). localStorage `ti-garimpo`.
- Mensagens ao app: `garimpo` {anuncio,titulo,texto} → som (SystemSounds.Exclamation) + Notice (ilha) + balão do Windows (_tray);
  `garimpoEstado` {ligado} → `PaginaWebView.GarimpoLigado` + `AppSettings.GarimpadorAoIniciar`.
- Fechar o Mercado com o garimpador ligado só esconde a janela. Ao iniciar o app com ele ligado, abre o Mercado após 20 s e esconde.
- Mercado agora funciona também no MODO LEVE: `EconomyClient.ListarMercadoAsync(JsonObject)` (lê a resposta "market"/aba vitrine);
  `BrowserSession.ListarMercadoAsync` usa o eco quando não há página; o delegate escolhe conta com página ou no modo leve.
- Teste Playwright (scratchpad teste-garimpo.js): ids 1,2 marcados; o 3 novo avisou em gemas e coins.
- PENDENTE: sniper próprio — perguntar ao usuário se é de hunts (raros/shiny, como o Rotom) ou do mercado.

## 18. Sniper de preço do mercado (só avisa; lançado na 4.1.0, zip no branch arquivos-4.1.0)
- O usuário pediu avisar E comprar sozinho. RECUSEI a compra automática: o RMT (dinheiro real) tem sorteio de 3 s na liberação
  do anúncio e retenção "para evitar bots e macros", e pode pedir 2FA a cada compra (`enviarProtegido('compra', market.comprar)`).
  Auto-compra = driblar o antibot → risco de ban e injusto. Não implementar; se pedirem de novo, explicar isso.
- Painel "Sniper de preço" no Mercado PvP: a cada 30 s lê a pág. 0 (recentes, gemas e coins), avisa anúncio NOVO se:
  (a) cabe na "Minha lista" (nome + preço máx + moeda + Só P5), ou (b) "Abaixo do normal": ≥ X% (padrão 30) abaixo da mediana
  da mesma espécie|potência|moeda (≥3 amostras; referência = Buscar + olhadas + 10 págs/moeda a cada 15 min). localStorage `ti-sniper`.
- Avisos usam a mesma mensagem `garimpo` (som/ilha/balão). Clicar no balão do Windows abre o anúncio no jogo (VerAnuncio; precisa
  da página do jogo aberta). `garimpoEstado` = garimpador OU sniper ligado (mantém o Mercado vivo escondido).
- Teste Playwright (scratchpad teste-sniper.js): Charizard 500 vs ≈1.070 → "53% abaixo"; Garchomp 900 ≤ 1.000 (lista) → avisou;
  Garchomp 5.000 ignorado. `market.medias` do jogo é só para ITENS (não Pokémon).

## 19. Kick: "Botão de pontos não achado" no resgate (lançado na 4.1.1, zip no branch arquivos-4.1.1)
- Causa provável: o resgate (ResgatarScript/RecompensasScript em BrowserSession.Live.cs) achava o botão de pontos da Kick só por
  texto 100% numérico; a Kick mostra "1,2K"/"12K". A LEITURA do saldo (PontosScript) já usava data-testid/class "point" + sufixo K.
- Agora os dois scripts usam `kickBotaoDePontos()`: 1) o mesmo seletor da leitura do saldo (data-testid/class "point", aria-label),
  2) número exato do saldo (com K/M), 3) qualquer botão curto com número > 0, 4) aria-label/title "points".
- Sem botão, o resultado traz `vistos` (botões e elementos com "point") no log: usar para ajustar se a Kick mudar de novo.
- Testado só em páginas falsas (kick.com não é acessível daqui): "1,2K", data-testid "12K", "1.234", aria-label → acha e clica.

## 20. Mercado PvP não abria + resgates Kick/Twitch (lançado na 4.1.2)
- Mercado: com garimpador/sniper ligado a janela fica ESCONDIDA; reabrir só fazia Activate. Agora `aberta.Show()` antes (MainWindow.xaml.cs).
- Resgate (ResgatarScript): confirmar agora procura DENTRO da janela da recompensa (role=dialog/popover/modal visível):
  RequiredPointsButton, texto resgatar/redeem/confirmar/trocar/claim, ou o botão com o PREÇO (Twitch mostra só "10.000").
  Log ganhou `confirmou` (botão clicado), `depois` (mensagens após o clique) e, sem botão, `janelas` + `vistos`.
- Sintomas do usuário (4.1.1): Kick "Clicou, mas os pontos não caíram"; Twitch (10h) "Botão Resgatar não achado".
  Teste em página falsa estilo Twitch: confirmou "10.000" e resgatou. PEDIR as linhas "resgate" do log real para acertar a Kick.
- LOG REAL analisado (app.log do usuário): a causa era clicar MENSAGEM DO CHAT ("Fulano resgatou Bônus +15% XP…",
  ou o botão do nome "Gusmo9" ao lado) em vez do cartão. Quando acertava o cartão ("200Bônus +15% XP PokeIdle") resgatava.
  Correção: procura primeiro os botões DENTRO da janela de pontos aberta (`R.onde = 'janela'`), e descarta qualquer
  elemento cujo pedaço de até 5 pais (<200 letras, sem passar da janela) tenha "resgatou/redeemed". Twitch: o "pelo preço"
  também ignora o chat. Testado com páginas falsas (Kick 1h/3h e Twitch 10h): clicou o cartão certo e confirmou.
- Página de erro (chrome-error://, internet caiu): LerPontosAsync agora reabre a live (no máx. a cada 2 min; `ErroDeRedeEm`).
- Lançado como 4.1.2 (arquivos na branch arquivos-4.1.2; release criada pelo usuário com gh).

## 21. Shinies vistos no Painel + README novo (4.1.3)
- Cartão da conta (CartaoRam): "Shinies vistos" e "Capturados" separados. O contador já existia (aparição shiny, mesma regra do
  `sessao-hunt.mjs` do jogo); faltava mostrar. Chance base 1/24.000: 0 na sessão é normal.
- README refeito; detalhes técnicos em `docs/`. Telas de `docs/img` usam contas fictícias.
- `tools/zsync_manifest.mjs`: mesmo formato do .py, para PCs sem Python.

## 22. Regras novas do jogo, v1.588.9 (4.1.4)
- Termos de 27/12/2026, seção 5: proibida toda automação de fora do jogo (48 h até ban permanente). Mensagem fixada por um adm no
  chat: /hunt, troca de hunt e resgates Twitch/Kick ainda permitidos; RMT, PvP, Torre e o que prejudica outros, não.
- Removidos: Rotom Sniper (`RemoverRotomAsync` tira dos perfis), Garimpador P5 e Sniper de preço.
- Top Catch mantido (desligado de fábrica): o usuário informou que ainda é permitido; não está na mensagem fixada.
- `Regras20261227`: desliga uma vez passe, auto-compra e tier da Outland. Melhor hunt e /hunt ficam como estavam.
- `captcha.pedir`: `BrowserSession.Verificacao.cs` sai do modo econômico e espera a pessoa. NUNCA responder pelo usuário.
- Montador PvP: alcance por espécie vem de `/shared/alcances-pvp.mjs` (antes só pela conta dos atributos).
- `StartAsync`: abertura da página com limite de 60 s e nova tentativa (o WebView2 travou 1 vez no autoteste ao reabrir logo após fechar).

## 23. PvP no Painel (4.1.5)
- `BrowserSession.Pvp.cs`: pede `pvp.mensal` (página 0) a cada 10 min e lê `eu` da resposta `pvpMensal`. `vaga` = colocação premiada; `pos` conta
  também quem não concorre, não usar. Com a página aberta, quem pede é o `conta-relay.js` (nunca com a tela do ranking aberta).
- Pontos da temporada continuam vindo do Tracker (`PvpRankService`).
- Trava ao reabrir a conta com o Painel na frente: a grade recolhida não refazia o layout e o WebView2 ficava sem janela.
  Correção em `AccountPanel.OnPaginaTrocada` (`ApplyTemplate`); o teste das regras reproduz o caso.
- Venda (jogo 1.595.14): vale o nível de captura da espécie; no Safari, `nivelAoCapturarSafari` do evento, não o dobro.
- Saiu o botão "Copiar para o Claude"; o relatório continua em `jogo-novidades.txt`.
