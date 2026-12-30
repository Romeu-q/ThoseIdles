<div align="center">

<img src="docs/img/icone.png" width="112" alt="Ícone do ThoseIdles">

# ThoseIdles

**Suas 4 contas do [PokeIdle.io](https://pokeidle.io/) em uma janela só.**

[![Versão](https://img.shields.io/github/v/release/Romeu-q/ThoseIdles?label=vers%C3%A3o&color=e9b55a)](../../releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Romeu-q/ThoseIdles/total?label=downloads&color=34c98e)](../../releases)
[![Licença](https://img.shields.io/github/license/Romeu-q/ThoseIdles?label=licen%C3%A7a&color=7aa8f5)](LICENSE)
![Windows 10 e 11](https://img.shields.io/badge/Windows-10%20e%2011-2b2b2b)

### [⬇ Baixar o ThoseIdles.exe](../../releases/latest)

[Começar](#começar) · [Recursos](#recursos) · [Automações](#automações) · [Segurança](#é-seguro) · [Guia completo](docs/guia.md)

<img src="docs/img/painel.png" alt="Painel do ThoseIdles com as quatro contas lado a lado">

<sub>Telas com dados de demonstração.</sub>

</div>

## Começar

1. **Baixe** o `ThoseIdles.exe` em [Releases](../../releases/latest). É um arquivo só e não precisa instalar o .NET.
2. **Abra** e use o **+** embaixo para acrescentar contas (até 4).
3. **Entre no jogo** em cada uma. O login fica salvo, com sessão separada por conta.

Depois disso o app se atualiza sozinho, baixando só o que mudou e conferindo o SHA-256.

> Antes de deixar rodando, veja as [automações](#automações): algumas já vêm ligadas.

## Recursos

<table>
<tr>
<td width="42%"><img src="docs/img/cartao.png" alt="Cartão de uma conta no Painel"></td>
<td>

### Tudo de cada conta, num cartão

- XP e ouro por hora, com gráfico
- Progresso do treinador e do Pokémon em campo
- **Shinies vistos e capturados** na sessão
- **Pontos do PvP** e a colocação no ranking do mês, que premia do 1º ao 2.000º
- Abates, capturas e drops, inclusive da Outland
- Bônus de XP ativos e quanto tempo falta
- Estoque de bolas e para quantos dias dá

### Leve quando você não está olhando

No **Modo −RAM**, a conta continua conectada e caçando sem a página do jogo aberta. A **Tela mínima** deixa
caçar, trocar o time e mexer no Depot por ali mesmo.

</td>
</tr>
</table>

| | |
|---|---|
| **Lives e metas** | Twitch e Kick em segundo plano, juntando pontos para os bônus do jogo |
| **Mercado PvP** | Consulta das ofertas com os filtros do RMT e o Poder PvP de cada Pokémon; não compra nem vigia nada |
| **Montador PvP** | Time, fraquezas e posição sugerida; puxa os times de um jogador pelo nick |
| **Objetivos** | Diárias e semanais, que voltam sozinhas na virada |
| **Avisos no Discord** | Alertas por webhook, se você configurar |
| **Ferramentas** | PokéIdle Hub, Tracker PvP, Precificador, Gacha de ovo shiny e exportação de shinies em TXT |

<table>
<tr>
<td width="50%"><img src="docs/img/montador-pvp.png" alt="Montador de time PvP"></td>
<td width="50%"><img src="docs/img/gacha-ovo.png" alt="Gacha de ovo shiny"></td>
</tr>
<tr>
<td align="center"><sub>Montador PvP</sub></td>
<td align="center"><sub>Gacha de ovo shiny</sub></td>
</tr>
</table>

### Atalhos

| Atalho | O que faz |
|---|---|
| `Ctrl+1` … `Ctrl+4` | vai para a conta |
| `Ctrl+Tab` | próxima conta |
| `Ctrl+G` | alterna entre grade e uma conta grande |
| `Ctrl+K` | menu de ferramentas |
| `Ctrl+Espaço` | abre a ilha |
| `Ctrl+,` | configurações |

## Automações

> [!WARNING]
> Desde 27/12/2026, os [Termos do PokeIdle](https://pokeidle.io/terms.mjs) (seção 5) **proíbem automação de fora do jogo**, com
> suspensão de 48 horas até banimento permanente. No mesmo período, uma mensagem fixada pela equipe no chat do jogo disse que
> automações de /hunt, troca de hunt e resgates na Twitch/Kick **ainda são permitidas**, e que RMT, PvP, Torre e tudo que
> prejudique outros jogadores **não são**. O texto dos Termos continua mais rígido que o chat, e isso pode mudar.

O ThoseIdles **pode fazer ações no jogo por você**. As ações dentro do jogo vêm **desligadas** numa instalação nova; você escolhe o que ligar.

| Automação | De fábrica | O que a equipe disse no chat |
|---|:---:|---|
| Ir para a melhor hunt de XP | desligada | permitida (troca de hunt) |
| Pegar o prêmio diário do passe de batalha | desligada | não citado |
| Comprar bolas, poções e revives | desligada | não citado; gasta o ouro do jogo |
| Usar o maior tier liberado da Outland | desligada | não citado |
| Ultra economia | ligada | não citado; conta fora da tela entra em modo econômico após 2 min |
| Extensão [/hunt for PokeIdle](docs/guia.md#extensão-hunt-for-pokeidle) | desligada | permitida (/hunt); feita por terceiros, baixada da loja do Chrome |
| Coletar o baú de pontos da Twitch | com a live aberta | não citado |
| Resgatar bônus da Twitch e da Kick por meta | desligada | permitido no jogo; pode contrariar os termos da Twitch e da Kick |
| Bot do Top Catch | desligada | não citado na mensagem fixada |

A Rotom Sniper, o Garimpador P5 e o Sniper de preço **saíram na 4.1.4**, porque automatizam o Mercado (RMT).

Quando o jogo pede a **verificação de humano**, o app para as automações daquela conta, abre a página do jogo e avisa. Quem responde é você.

O uso é por sua conta e risco. Confira as regras do jogo e das plataformas antes de ligar cada uma.

## É seguro?

- **O app não pede nem guarda sua senha.** O login acontece na página oficial, dentro do navegador embutido.
- **Não tem telemetria, anúncios nem servidor próprio.**
- **Os dados ficam no seu PC**, em `%LOCALAPPDATA%\ThoseIdles`. O token do modo econômico é criptografado com o DPAPI do Windows.
- **O código está todo aqui.** Você pode ler e [compilar o seu](docs/compilar.md).

O Windows pode mostrar o aviso do SmartScreen ao abrir um `.exe` pouco conhecido. Baixe só pela página de Releases deste repositório.

<details>
<summary><b>Com quem o app se comunica</b></summary>

| Destino | Para quê |
|---|---|
| `pokeidle.io` | o jogo, o modo econômico e o Tracker PvP |
| `pokeidleguide.io` | PokéIdle Hub |
| `briaoale.github.io` | Tools / Precificador |
| `twitch.tv`, `kick.com` | lives e resgates |
| Google, Discord, Twitch, Kick, Cloudflare | login e captcha do próprio jogo |
| `clients2.google.com` | baixar e atualizar as extensões |
| `api.github.com`, `github.com` | verificar e baixar atualizações |
| `pokeapi.co`, `raw.githubusercontent.com`, `cdn.jsdelivr.net` | dados e imagens dos Pokémon |
| `corsproxy.io`, `api.allorigins.win` | caminho alternativo do Montador PvP para consultar o Tracker |
| `discord.com` | avisos, só com o seu webhook configurado |
| `go.microsoft.com` | instalar o WebView2, se faltar no PC |

As páginas abertas dentro do app também carregam o que carregariam em qualquer navegador.

</details>

## Consumo de memória

| 4 sessões da mesma página | Processos | RAM |
|---|---:|---:|
| 4 Chromes separados | 36 | 628 MB |
| 1 Chrome com 4 perfis | — | 329 MB |
| **ThoseIdles** | **10** | **213 MB** |

Medido com uma **página neutra**, não com o jogo, cujo consumo se soma em todos os casos.
Veja [como foi medido e como medir no seu PC](docs/testes-e-benchmark.md#benchmark-chrome--thoseidles).

## Documentação

- [Guia de uso](docs/guia.md): cada tela e função em detalhe
- [Arquitetura e segurança](docs/arquitetura.md): como funciona por dentro
- [Compilar](docs/compilar.md): gerar o `.exe` a partir do código
- [Testes e benchmark](docs/testes-e-benchmark.md)

Achou um problema ou tem uma ideia? [Abra uma issue](../../issues).

---

<div align="center">
<sub>Licença <a href="LICENSE">MIT</a>. Projeto independente, feito por fã, sem vínculo com o PokeIdle.io nem com os titulares de Pokémon.</sub>
</div>
