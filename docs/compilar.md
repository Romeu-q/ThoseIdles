# Compilar o ThoseIdles

[← Voltar ao README](../README.md)

## Requisitos

- Windows 10 (1809+) ou 11, x64.
- **Microsoft Edge WebView2 Runtime (Evergreen).** Já vem no Windows 11 e na maioria dos Windows 10
  com Edge atualizado. **Se faltar, o app oferece instalar sozinho:**
  1. baixa o instalador oficial da Microsoft (~2 MB, `go.microsoft.com`);
  2. confere a assinatura digital (Authenticode, assinante Microsoft Corporation);
  3. instala em silêncio (sem administrador, só para o usuário) e reabre.

  Para instalar à mão: <https://developer.microsoft.com/microsoft-edge/webview2/> → "Evergreen
  Bootstrapper". É um componente da Microsoft, compartilhado e atualizado pelo Windows; o exe do app
  continua pequeno por isso.
- Para compilar: .NET SDK 10 (LTS). Testado com SDK 10.0.302, WebView2 SDK 1.0.4258.31 e Runtime 155.0.4283.45.

## Compilar e gerar o `.exe`

```bash
dotnet build ThoseIdles.slnx -c Release
```

**Executável único, sem precisar instalar o .NET** (recomendado):

```bash
dotnet publish src/ThoseIdles/ThoseIdles.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64
```

Resultado: `publish/win-x64/ThoseIdles.exe` (~159 MB, sem compressão de propósito; veja [Testes e benchmark](testes-e-benchmark.md)).
Ele ainda depende do WebView2 Runtime.

> **Compile de uma pasta de caminho curto** (ex.: `C:\ti`). Numa pasta muito funda, a compilação do XAML falha
> em silêncio ("Filename too long" nos arquivos temporários) e sai um `.exe` que fecha ao abrir com
> *"Não é possível localizar o recurso 'app.xaml'"* — foi o que aconteceu com o primeiro build da v1.2.4.
> Para publicar, extraia o commit numa pasta curta e compile lá:
>
> ```bash
> mkdir -p /c/ti && git archive HEAD | tar -x -C /c/ti
> ```
>
> Se sobrar um `ThoseIdles_*_wpftmp.csproj` em `src/ThoseIdles` depois de um build que falhou, apague-o
> (o `dotnet build` reclama de "mais de um arquivo de projeto").

**Autotestes** (abrem o app sozinho, com um servidor de jogo falso, e gravam o resultado em JSON):

```powershell
$env:TI_SELFTEST_ONLY = 'jogo'   # só os testes do jogo (Resumo, modo econômico, Market, ranking, novidades…)
src\ThoseIdles\bin\Debug\net10.0-windows\ThoseIdles.exe --data-root "$env:TEMP\ti-teste" --selftest "$env:TEMP\ti-teste\run.json"
```

Os testes do ranking usam a extensão /hunt instalada em `%LOCALAPPDATA%\ThoseIdles\extensions\hunt` (o app baixa
quando a opção "Extensão /hunt" está ligada); sem ela, esses testes são pulados.

**Executável pequeno, dependente do .NET 10 Desktop Runtime instalado:**

```bash
dotnet publish src/ThoseIdles/ThoseIdles.csproj -c Release -r win-x64 --self-contained false -o publish/fd
```

**Launcher (opcional):** foi o arquivo das Releases até a 3.1. Hoje o `ThoseIdles.exe` é publicado direto e se atualiza sozinho.

```powershell
powershell -ExecutionPolicy Bypass -File tools/publish-launcher.ps1
```

Resultado: `publish/launcher/ThoseIdlesLauncher.exe` (executável único que já traz o `ThoseIdles.exe`
compactado e assinado por SHA-256 lá dentro, validado pelo `--selftest` em 14 itens). Na instalação, ele
extrai o `ThoseIdles.exe` descomprimido em `%LOCALAPPDATA%\ThoseIdles\App` (preservando o baixo consumo de
RAM em execução), instala a si mesmo em `%LOCALAPPDATA%\ThoseIdles\Launcher`, cria os atalhos na Área de
Trabalho e no Menu Iniciar, registra o desinstalador em "Aplicativos Instalados" do Windows e, nas próximas
versões, baixa apenas o novo `ThoseIdlesLauncher.exe` da Release com barra de progresso.

**Atualização por diferença:** cada Release leva o `ThoseIdles.exe` e o `ThoseIdles.exe.zsync`, gerado por
`tools/zsync_manifest.py` (ou `node tools/zsync_manifest.mjs`, sem Python). Com ele, o app baixa só os blocos que mudaram.

**Ferramenta de benchmark:**

```bash
dotnet publish tools/MemBench/MemBench.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish/membench
```

