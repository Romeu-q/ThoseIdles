# Guia de uso

[← Voltar ao README](../README.md)

## A janela

- **Barra lateral:** Painel, Contas, uma conta grande ou todas lado a lado, Lives, Canais e metas, Objetivos, Montador PvP,
  Gacha de ovo shiny, Mercado PvP, os sites da comunidade (Hub, Tracker, Tools), Atualizar app e Configurações.
- **Topo:** quantas contas estão conectadas e a RAM usada; a **ilha** no centro, com a conta à vista e os avisos; e o menu
  Ferramentas.
- **Embaixo:** uma pílula por conta (clique para trocar, **+** para usar mais uma, até 4).
- **Atalhos:** Ctrl+1…4 e Ctrl+Tab trocam de conta · Ctrl+G alterna uma conta/todas · Ctrl+K abre as ferramentas ·
  Ctrl+Espaço abre a ilha · Ctrl+, abre as configurações.
- **Tamanho de cada tela (arrastar):** na grade 2x2 há uma divisória entre as linhas e uma divisória
  **em cada linha**, independentes entre si. Assim cada conta pode ter largura e altura próprias. No
  modo "uma conta", a divisória ajusta a largura da coluna de miniaturas. Duplo clique numa divisória
  volta ao meio. As posições ficam salvas. Arrastar só muda o tamanho: nenhuma conta recarrega.
- **Zoom de cada conta:** botões −/+ no cabeçalho (passos de 10%) ou Ctrl + roda do mouse na página.
  Fica salvo por conta. "Zoom de todas as contas", nas configurações, ajusta as 4 de uma vez.
- **Configurações:** Geral, Automático, Desempenho e Lives. "Mostrar opções avançadas" traz medição de memória e DevTools.

Dados em `%LOCALAPPDATA%\ThoseIdles\`. O app se chamava "PokeIdle Multi": se existir a pasta antiga
`%LOCALAPPDATA%\PokeIdleMulti`, ela é movida para a nova na primeira abertura, com logins,
configurações e extensão.

| Caminho | Conteúdo |
|---|---|
| `settings.json` | preferências (nomes, layout, janela, opções, `allowedHosts`) |
| `WebView2\` | os 4 perfis (sessões) |
| `logs\app.log` | log com rotação |
| `benchmark\` | `startup-*.csv` (linha do tempo), `memoria-app-*.csv`, `snapshot-*.csv` |

`allowedHosts` pode ser editado no `settings.json` (com o app fechado), caso o site passe a usar outro
provedor de login.

## Extensão "/hunt for PokeIdle"

A [/hunt for PokeIdle](https://chromewebstore.google.com/detail/hunt-for-pokeidle/mhnplloljgchpfpcpbhmcokmnefodjnh)
é um guia de hunts que o próprio jogo recomenda nos comandos `/guia` e `/hunt`. Ela desenha um painel
sobre o seu Pokémon com as melhores hunts por XP/h e gold/h. O app pode carregá-la em cada conta.

**Como usar:** ⚙ Configurações → **Baixar / atualizar**. O app baixa a versão atual da loja, valida e
liga a extensão (as contas abertas são reabertas, continuam logadas). Em cada painel aparece o botão 🔍
para ligar ou desligar a extensão só naquela conta; ele recarrega só aquela conta. A caixa "Usar nas
contas" desliga a extensão em todas.

**O que foi verificado no código dela (v1.0.2):**

- Só tem content scripts (MV3, `world: MAIN`) que rodam só em `https://pokeidle.io/*`. Não tem service
  worker, popup nem permissões.
- O `hook.js` só **acrescenta um ouvinte** às mensagens do WebSocket do jogo. Não envia, não altera e
  não clica em nada: não é automação.
- Os `fetch`/`import` buscam só módulos e JSONs do próprio pokeidle.io (as fórmulas do jogo). Nada vai
  para outro servidor.
- Grava só no `localStorage` do pokeidle.io, que no app é separado por conta.

**Proteções do app:**

- A extensão **não vem junto com o app** (não tem licença declarada). É baixada do servidor de
  atualização do Google quando você clica no botão.
- Antes de instalar, o manifesto é validado: só são aceitos content scripts em `https://pokeidle.io/*`,
  sem `permissions`, `host_permissions`, `background`, popup ou outras páginas, e sem caminhos com `..`.
  Se uma versão futura pedir mais do que isso, **ela é recusada** e o motivo aparece na tela.
- Com a extensão desligada, o ambiente WebView2 é criado com `AreBrowserExtensionsEnabled=false`.

**Atualização automática** (opção "Atualizar automaticamente", ligada por padrão). O WebView2 não
atualiza extensões sozinho como o Chrome, então o app faz isso:

- Consulta a loja ao abrir (até 8 s, antes de abrir as contas) e depois a cada 12 h, pelo mesmo
  protocolo de atualização que o Chrome usa.
- Se houver versão nova, baixa e confere o **tamanho e o hash SHA-256** informados pela loja, depois
  valida o manifesto (mesmas regras acima).
- **Nenhuma conta é recarregada sozinha.** Contas que abrirem depois já usam a versão nova. As contas
  abertas passam a usá-la quando você recarregar ⟳ ou reabrir a conta. "Baixar / atualizar" aplica
  na hora em todas.
- Sem rede ou com a loja fora do ar, o app tenta de novo na próxima rodada, sem incomodar.

**Custo medido:** com as 4 contas no pokeidle.io (sem login), ligar a extensão não criou nenhum
processo novo (15 → 15) e mudou a memória em +9 MB no total, dentro do ruído. Sem login ela só
instala o hook. Logada, ela carrega o catálogo do jogo, e o custo real só dá para medir com as suas
contas (o detalhamento por conta na barra superior mostra isso).

## Modo econômico (conta conectada sem a página do jogo)

A página do jogo logada usa ~300–330 MB por conta. No **modo econômico** (botão **Eco** no cabeçalho
da conta), o app fecha a página e mantém a conta conectada com um **cliente leve** dentro do próprio
app, sem página, sem JavaScript e sem processo extra. A caçada continua, porque o servidor do jogo
caça enquanto a conta está conectada (e segura a hunt por 90 s se ela cair). As lives da Twitch da
conta continuam abertas. "Abrir o jogo desta conta" volta para a página normal.

- **Permitido pelos termos do jogo** (seção 5: "Automações são permitidas", até 4 contas por pessoa,
  sem explorar falhas nem sobrecarregar o servidor). O cliente faz só o que o cliente oficial faz para
  manter a conexão: o mesmo `hello` (nick, token e id do aparelho que o jogo guardou no navegador da
  conta), `ping` a cada 25 s e reconexão com espera crescente (2 s → 60 s). Além disso, manda ações de jogo
  em dois casos: quando **você clica** num botão da tela mínima abaixo e quando uma das
  [automações](../README.md#automações) está ligada (auto-compra, melhor hunt, passe…).
- Se o jogo recusar (conta aberta em outro lugar, código 4001; IP bloqueado, 4003; ou erro na
  entrada, como token inválido ou rede cheia), o cliente **para e avisa**, sem insistir.
- Nick, token e id do aparelho ficam guardados **criptografados com o DPAPI do Windows** (só o seu
  usuário do Windows lê). Se o servidor renovar o token, o app guarda o novo e o entrega à página
  quando você abrir o jogo de novo.
- A conta reabre em modo econômico quando o app abre. Limpar os dados da conta desliga o modo e apaga
  as credenciais guardadas.
- **Validado contra um servidor que imita o do jogo** (autoteste). Com o servidor real e uma conta
  real, isso ainda depende do seu teste: se o servidor do jogo pedir algo que o navegador manda e o
  cliente leve não manda, o status da conta vai mostrar o motivo.

## Jogar pelo modo econômico (a versão mínima do jogo)

Com a conta em modo econômico, o painel dela vira uma **tela mínima do jogo** (nativa do app, sem a página):
nick, nível, barra de XP e as moedas no alto; o que a conta está fazendo (hunt, Pokémon em campo, ouro/h,
XP/h, abates/h, capturas, shinies); e cinco abas:

- **Caçar:** no topo, as **🏆 melhores hunts de XP agora** (as 5 primeiras) para o **Pokémon em campo**, com **▶ Caçar**
  em cada uma; depois, todas as hunts do jogo, com busca (as de nível maior aparecem apagadas; a hunt de agora fica
  marcada e a melhor leva "★ melhor XP agora"; as da Outland levam 🌌). **É a mesma conta do /hunt ("Onde caçar?")
  do jogo**: com a extensão /hunt instalada (opção "Extensão /hunt"), o app roda o motor **dela** numa janela escondida
  e sem login (perfil temporário, que não guarda nada), entregando a ele o estado da conta como o servidor mandou —
  então os números batem com o painel do jogo: **abates/h de cada hunt** (o ritmo do mapa), "mata em", risco, a
  vantagem dos golpes e os bônus de XP do servidor. Sem a extensão, cai para a Calculadora do Hub (aproximado: abates/h
  iguais em todas as hunts) e o cartão avisa. Só calcula com a aba à vista; renova a cada 5 min ou quando o Pokémon, o
  nível ou os bônus mudam (**↻ Recalcular** força).
- **Time:** o time (até 5) com vida; **Em campo** troca o Pokémon que luta; **Tirar** manda para o Depot.
- **Depot:** os Pokémon guardados (shinies primeiro, depois do maior nível), com busca e páginas de 25;
  **→ Time** (na vaga livre), **🔒 Coleção / 🔓 Soltar** (a Coleção protege da venda e das automações) e
  **Vender** — sempre com confirmação, com aviso extra para shiny ou Potência 4+. O Pokémon inicial e os da
  Coleção não vendem. Não existe venda em lote.
- **Bolas e automação:** os interruptores do jogo (bola até capturar e sem parar — do VIP —, reviver, poção e
  voltar à hunt), as bolas que a automação usa (com a quantidade) e **+100 / +1.000** para comprar na loja (com
  confirmação). O pedido leva as automações **inteiras**, como o jogo faz (o limiar de HP e a Coleção seguem).
- **Registro:** abates, capturas, shinies, níveis e as recusas do servidor.

**Market e auto-compra:** das poções, o app mostra só a **Golden Potion** e a **Ultimate Potion** (a Golden vem do próprio jogo, dos itens do servidor). A auto-compra repõe **somente Ultra Ball, Max Revive e Golden Potion**, sempre na **quantidade máxima** (o "Máx" da loja: até 9.999, limitado pelo ouro), quando o estoque cai abaixo do mínimo; só esses três têm o botão **Auto**.

**Ouro da sessão:** soma o ouro dos abates **e o valor de venda (estimado) dos Pokémon capturados**, com a conta do jogo: valor da espécie × (1 + Nv/50, até o Nv 100) × qualidade × 10 se shiny. O Resumo mostra quanto disso veio das capturas.

**Novidades do jogo:** a cada 6 horas o ThoseIdles confere se o PokeIdle lançou versão nova (pela mesma lista de novidades que o jogo mostra: `/shared/aviso-jogo.mjs`, com os textos em `/i18n.mjs`). Quando lança, ele renova os dados do jogo que guarda (catálogo de espécies e valores de venda), mostra uma faixa com a versão e abre o changelog em **Ver novidades**, apontando **o que pode ter afetado o app**: os assuntos do changelog que o ThoseIdles usa (Market, Outland, hunts, Centro, automações…), as regras do jogo que o app copia e mudaram (valor de venda, tiers da Outland) e campos que o servidor parou de mandar. O botão **Copiar para o Claude** copia tudo para colar numa conversa e pedir a adaptação. O app não muda o próprio código sozinho.

**Visual:** tema escuro único, com cartões e números animados. Shiny, drop raro e nível novo soltam confete no cartão da conta. **Reduzir animações**, em Configurações → Geral, desliga os movimentos.

**Próximo nível do Pokémon:** no Resumo, a linha "Próx. nível" mostra quando o Pokémon em campo sobe o próximo nível, os marcos (+10 níveis, a próxima centena e o próximo milhar), o ritmo em XP/h e níveis por hora e o nível em 24 h. O ritmo é o XP REAL que ele ganha nos abates (o `xpPokemon` de cada um, já com VIP, boosts, evento, guild, Kick e Atrasados), medido desde que ele entrou em campo nesta hunt (aparece depois de 3 min e 10 abates). A curva de XP é a do jogo, conferida com o que o servidor manda. Se um bônus com prazo acaba antes do próximo marco, a linha avisa que o ritmo vai cair. O painel do modo econômico mostra o tempo até o próximo nível. Na caixa **🎯 Nível desejado do Pokémon** (topo do Resumo) você digita um nível, e cada conta mostra em quantos dias o Pokémon em campo chega lá, com data e hora previstas, no ritmo de agora.

**Uma só:** o botão "Uma só" mostra uma conta na janela inteira, e os nomes das contas na barra trocam qual aparece. As outras ficam **ocultas e conectadas**: o Chromium para de desenhar as páginas delas (bem menos GPU e processador), mas o jogo segue rodando. Com a janela **minimizada**, nenhuma conta é desenhada. A cada 10 min (ou quando a RAM livre do PC cai abaixo de 1 GB) o log anota o consumo do app e a RAM livre, para investigar travadas.

**Shield do Novato (jogo 1.436.0):** quem está abaixo do nível do Boost dos Atrasados do dia joga o Dia Sazonal protegido (o selvagem do tipo do dia fica como num dia comum). O ranking da melhor hunt leva isso em conta, a origem do cálculo mostra "🛡 Shield do Novato" e o Resumo mostra o Shield na linha de bônus.

**Melhor hunt:** o Resumo mostra sempre a **melhor hunt de XP** e a **melhor da Outland**, com o degrau da conta (a escada da Outland: 40 degraus, do ×1 no Nv 150 ao ×20 no Nv 65.000, liberados pelo nível do treinador; o multiplicador vale para os drops). A aba Caçar lista o top 5 de XP e, se a melhor da Outland ficar fora dele, ela vem junto.

Na faixa de abas ficam **🏥 Centro** (volta ao Centro Pokémon), **💊 Curar** (só dentro do Centro) e
**✋ Desistir** do combate (pede confirmação). **Abrir o jogo completo** sai do modo econômico.

**Modo -RAM em todas:** no menu Ferramentas (Ctrl+K), liga o modo econômico em todas as contas abertas e mostra o Painel.
Clicar de novo reabre os jogos.

## Painel

O **Painel** mostra um cartão por conta, com as contas rodando por trás. O app abre nele por padrão. Cada cartão traz:

- hunt, Pokémon em campo, estado da conexão e tempo de sessão;
- progresso do nível do treinador e do Pokémon, com a previsão do próximo nível;
- **XP/h e ouro/h**, com mini-gráfico, e o bônus de XP somado (VIP, lives, evento, guild…);
- o que a sessão rendeu: ouro, autovenda, XP, abates, **shinies vistos** e **shinies capturados**;
- pokébolas, drops da sessão e os **drops da Outland**, que ficam guardados entre as sessões.

As taxas por hora contam desde que a conta entrou na hunt de agora. **Resetar sessão** zera os números da sessão; o total do dia
e os drops da Outland ficam.

> **Shinies vistos:** é a bola que revela o shiny. Um shiny conta como visto quando a bola é jogada nele, a mesma regra da
> prancheta de sessão do jogo.

## Lives da Twitch e da Kick (pontos do canal → bônus do jogo)

Desde a versão 1.4xx do jogo, a Twitch e a Kick funcionam igual: você junta os **pontos do canal**
assistindo às lives oficiais **logado na conta vinculada** e troca por **horas de +15%** (XP, Capture
Boost, Shiny Boost). Cada resgate vale 1 hora e as horas **se somam**, mesmo em canais diferentes. Na
Twitch, 1 hora de XP custa 300 pontos; na Kick, 200. Os pontos só caem com o **vídeo rodando na página
do canal**, por isso cada live do app é a página real, em segundo plano, muda e em 160p. **Cada live a
mais junta pontos em mais um canal ao mesmo tempo.**

O app:
- mostra o **saldo de pontos** na aba de cada live e no Resumo ("Pontos lives"); a aba ganha borda
  dourada quando já dá para resgatar 1 hora de XP;
- pega sozinho o **baú de bônus** da Twitch (+50 pontos, o mesmo clique que você faria);
- mostra no Resumo as horas de **Capture e Shiny Boost** resgatadas ("Bônus lives"), além das de XP.

**Resgate automático (só com meta escolhida):** em **Canais e metas**, escolha o bônus que cada live deve buscar. Quando os
pontos chegam no preço, o app resgata sozinho. Sem meta, o resgate fica com você. Resgatar sozinho pode contrariar os termos da
Twitch e da Kick: o risco é da sua conta.

 Cada live aparece numa faixa mínima do painel até o vídeo começar a tocar (o navegador não carrega vídeo numa página que nunca apareceu) e só então vai para o segundo plano, onde continua tocando. Medido num PC: 3 lives da Twitch + 2 da Kick numa conta custaram ~540 MB a mais em uso e
~2,5 GB reservados, com CPU de 1–5%. O antigo "modo leve" (player incorporado) foi retirado: ele não
ganha pontos.

**Como usar:**

1. Em cada conta, faça o "Vincular Twitch" do próprio jogo com a conta da Twitch daquela conta. O
   login fica no perfil da conta: cada conta pode ter uma Twitch diferente.
2. Na tela "Twitch" do jogo, clique nos canais. **Cada canal abre mais uma live** (o bônus soma por
   live), dentro daquela conta e em segundo plano: muda, com padrão de 160p, sem ocupar espaço. Clicar
   num canal que já está aberto não abre de novo. São até 10 lives por conta. Fora do app, o link
   abriria no seu navegador padrão, que tem outro login.
3. O botão 📺 no cabeçalho mostra **quantas lives** a conta tem e mostra ou esconde o painel. Escondidas,
   todas **continuam abertas**, como abas do Chrome em segundo plano. O painel tem uma aba por canal
   (clique para ver, × para fechar e esquecer aquele canal), mudo/som e abrir no navegador para a live
   escolhida, esconder, e 🗑 para fechar todas.
4. As lives reabrem sozinhas quando a conta abre (opção "Reabrir a live com a conta").

**Como funciona:** é um segundo WebView2 **no mesmo perfil da conta**, então tem o mesmo login da
Twitch e outra conta nunca o vê. Escondida, a página fica `hidden` para o navegador, como uma aba em
segundo plano. O vídeo nem é decodificado, mas o chat continua conectado, porque as flags
anti-throttling do app valem para ela também. Na aba escondida, o app também pede ao WebView2 meta de
memória baixa.

> O app **não** usa truques como abrir só o chat sem a live, nem bloqueia anúncios ou partes da página
> da Twitch: é a mesma página que você teria numa aba do Chrome.

**Kick.** Funciona do mesmo jeito. No jogo, o bônus da Kick vem de **resgates** (XP, captura,
shiny) pagos com os **pontos do canal**, e os pontos só vêm assistindo a live logado na Kick.

1. Faça o "Vincular Kick" do jogo em cada conta.
2. Na tela "Kick" do jogo, clique no canal. Ele abre como mais uma live da conta, escrita
   "canal (Kick)" na lista, com a mesma página real da Kick, no mesmo perfil, sem som e em 160p
   (`stream_quality=160` da própria Kick).

A live da Kick reabre com a conta e entra na recarga periódica, como as da Twitch. Não foi
verificado se a Kick conta pontos com a aba **escondida**. Se os pontos não subirem, deixe o painel
de lives aberto nessa conta (📺) e confira.

**Custo medido** (live real da Twitch, canal lofigirl, 4 contas abertas numa página neutra no lugar
do jogo, 45 s após abrir):

| | Memória total | Processos | CPU da máquina |
|---|---|---|---|
| 4 contas sem live | 214 MB | 10 | 0,0% |
| live **escondida** em 1 conta | 777 MB (+563 MB) | 36 | 0,1% |
| live **escondida** nas 4 contas | 2,24 GB (+2,03 GB, ≈ 520 MB por live) | 113 | 0,3% |
| para comparar: live **visível** nas 4 contas | 2,71–2,99 GB (≈ 640–714 MB por live) | 105–120 | 5,8–7,5% |

**Memória ao longo do tempo:** medindo uma sessão real (4 contas logadas + lives), as páginas do jogo
ficam estáveis (~330 MB cada), mas a live **cresce ~6 MB/min** porque o chat acumula mensagens. Por
isso o app **recarrega cada live a cada 5 min** (configurável em Configurações → Lives; 0 = nunca). As lives recarregam uma por vez, com 20 s entre elas, continuam
escondidas, e o jogo não é tocado. O chat fica fora só alguns segundos, e o jogo confere uma vez por
minuto.

**Várias lives na mesma conta** (canais reais gaules, alanzoka, kaicenat e ibai, todos de chat grande,
abertos um por vez na conta 1, todos escondidos):

| Conta 1 com… | Memória a mais (total do app) | Processos | CPU da máquina |
|---|---|---|---|
| 1 live | +585 MB | 35 | 0,3% |
| 2 lives | +781 MB (+196 MB) | 36 | 0,6% |
| 3 lives | +1,09 GB (+310 MB) | 37 | 1,1% |
| 4 lives | +1,28 GB (+190 MB) | 38 | 1,6% |

A **primeira** live de cada conta é a cara (~0,5–0,6 GB): ela carrega o site da Twitch e seus
processos (anúncios, extensões de canal). As **seguintes, na mesma conta,** custam ~0,2–0,3 GB cada,
porque as abas da Twitch do mesmo perfil dividem processos. Para o bônus acumulativo, empilhar lives
numa conta sai bem mais barato que espalhar.

## Exportar shinies para TXT

Na página **Shinies** do jogo aparece o botão **Exportar TXT**, ao lado do contador. Ele percorre
todas as páginas da lista, uma por vez, respeitando os filtros que estão na tela, e salva
`shinies-pokeidle-AAAAMMDD-HHmm.txt` na pasta **Downloads** no formato:

```
ESPECIE, POTENCIA, QUALIDADE, IVS, VALOR NO RMT
Charizard, P3, 87, 61 (hp 20 / atk 31 / def 10), 1500 Gemas
Gengar, P1, -, 42, - (à venda por 90000 ouro, não é RMT)
```

"Valor no RMT" é o preço do anúncio em **Gemas**; anúncios em ouro são indicados mas não contam
como RMT. O app só deixa a página baixar esse arquivo: qualquer outro download continua bloqueado.
Pode ser desligado em Configurações.

**Sem o app (Chrome/Edge):** o mesmo script existe como extensão em `extensions/shiny-export`.
Abra `chrome://extensions`, ative o **Modo do desenvolvedor**, clique em **Carregar sem compactação**
e escolha essa pasta.

## Botões do ThoseIdles no perfil

As ferramentas do app ficam **no seu perfil** (painel do treinador, à esquerda), numa linha logo
abaixo das moedas, com o mesmo visual delas: **📘 PokéIdle Hub** e, se ligado, **🎯 Sniper**. Nada
flutua por cima do jogo.

## PokéIdle Hub (Pokédex, Calculadora de XP, Vale a pena?, Mercado, Guias)

O [PokéIdle Hub](https://pokeidleguide.io/) dentro do app (opção "PokéIdle Hub" em Ferramentas
no jogo, ligada por padrão). Na ficha de qualquer Pokémon, junto de "Calcular" e "Comparar":

- **📘 Pokédex:** abre a Pokédex do Hub já buscando a espécie.
- **📈 Calcular XP:** abre a Calculadora de XP com a ficha colada (espécie, nível, Potência,
  Qualidade, stats e IVs, refino e AoE).
- **⚖ Vale a pena?:** cola a ficha como "o seu Pokémon de agora"; se a ficha for de um anúncio do
  mercado (tem botão de comprar), entra como o **candidato**.

**📈 Calcular XP no perfil (sem preencher nada):** abre a Calculadora de XP já com o **nível do
treinador**, o **Pokémon ativo** (espécie, nível, Potência, Qualidade, IVs) e os **bônus de XP
ligados agora** (VIP, XP Boost, XP Boost Pokémon, ranking e Boost da guild, Twitch, Kick, evento e
Atrasados), tudo lido do estado que o jogo já manda para a página. A cadência (abates/h) continua a
que você escolheu na Calculadora. O 📈 Calcular XP da ficha também leva o nível e os bônus.

**▶ Caçar:** cada hunt do resultado da Calculadora (rota otimizada, hunt fixa, ouro por hora) ganha
um botão **▶ Caçar**, que leva a conta para lá na hora: o app manda ao jogo a mesma mensagem do clique
no mapa (`hunt.select`). O servidor confere nível, trava de troca e luta; o resultado aparece num
aviso no canto do Hub. Não tira a conta do Safari (o jogo pede confirmação para isso). No modo
econômico, o cliente leve faz a troca.

No perfil, **📘 PokéIdle Hub** abre o site para as outras páginas (Hunt, Mercado, **Guias**…). O Hub
abre numa janela do app, no perfil da conta (o login do Discord dos Guias fica nela); links para fora
do Hub vão para o navegador padrão. A página do jogo só consegue pedir uma das páginas conhecidas do
Hub, com o texto da ficha; o app confere a origem da mensagem.

## Mercado PvP, Garimpador P5 e Sniper de preço

O **Mercado PvP** lista as ofertas de Pokémon do jogo com os filtros do RMT (tipos, shiny, P5, Mega, lendários, Z-Move, TM AoE,
faixas e ordem). Funciona também no modo econômico.

- **Garimpador P5:** avisa com som, na ilha e com notificação do Windows quando aparece um P5 acima dos seus mínimos de nota,
  qualidade e Poder PvP.
- **Sniper de preço:** avisa quando um anúncio da sua lista chega ao preço que você definiu ou fica bem abaixo do normal.

Os dois **só avisam, nunca compram**. Clicar na notificação abre o anúncio no jogo.

## Rotom Sniper (sniper do Mercado)

O sniper próprio do ThoseIdles foi removido. No lugar, o app carrega a extensão oficial **"Rotom Sniper - Assistente PokéIdle"** (Chrome Web Store, id `olccbpdjdkbfgondiiaicmlifhbcggmk`): ligue "Rotom Sniper" nas configurações e o app baixa a extensão do servidor do Google (o mesmo que o Chrome usa), confere o arquivo (SHA-256) e o manifesto, e carrega em cada conta. O painel dela ("Cockpit") abre no botão **🎯 Rotom** no topo da conta, numa janela do app no perfil daquela conta. Ela se atualiza sozinha: ao abrir o app e a cada 12 h o ThoseIdles procura versão nova na loja e, havendo, baixa, valida e aplica em todas as contas abertas (cada conta recarrega a página do jogo uma vez).

A validação aceita só o que a extensão usa hoje: scripts e recursos **só no pokeidle.io**, as permissões `storage` e `tabs`, um service worker e o painel. Uma versão futura que peça outro site, acesso a todos os sites ou outra permissão (cookies, por exemplo) é recusada e o motivo aparece na tela. A extensão não manda dados para fora: fala só com o pokeidle.io e baixa sprites do GitHub (PokeAPI).

Use por sua conta e risco: ela compra sozinha no Mercado pelas regras que você configurar.

## Atualização pelo próprio app

Ao abrir, e a cada 6 h, o app consulta a última Release deste repositório no GitHub (consulta
pública, sem login, sem enviar dados). Se houver versão mais nova, aparece uma faixa verde:

- **Atualizar agora:** baixa só as partes do `.exe` que mudaram (ou o arquivo inteiro, se preciso), confere o arquivo e reabre o app na versão nova.
  As contas voltam logadas, porque o login fica nos perfis, não no `.exe`. A conferência exige que:
  - o download venha do endereço de Releases deste repositório;
  - o **SHA-256** seja igual ao que o GitHub publica para o arquivo;
  - a versão dentro do `.exe` seja a da Release.

  Se algo não bater, nada é trocado.
- **Ver novidades:** abre a página da Release.
- **X:** dispensa o aviso daquela versão.

Em **Configurações → Geral → Procurar atualização** dá para consultar na hora. Se a pasta do app não
aceitar gravação (por exemplo, dentro de "Arquivos de Programas"), o botão abre a página para baixar.

