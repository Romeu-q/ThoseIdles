<#
.SYNOPSIS
    Compila o ThoseIdles.exe, empacota-o comprimido (GZip + SHA-256) dentro do ThoseIdlesLauncher.exe,
    publica SOMENTE o ThoseIdlesLauncher.exe em publish\launcher e valida os 14 itens do --selftest.
#>
param(
    [string]$OutDir = "publish\launcher",
    [switch]$SkipSelfTest
)

$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$outFull = if ([System.IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $repoRoot $OutDir }
if (Test-Path $outFull) { Remove-Item -Recurse -Force $outFull }
New-Item -ItemType Directory -Force -Path $outFull | Out-Null

$stageDir = Join-Path $env:TEMP ("ti-stage-" + [guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

# Em caminhos muito longos, a compilação XAML do WPF pode truncar arquivos temporários.
$buildRoot = $repoRoot
$substDrive = $null

if ($repoRoot.Length -gt 75) {
    $candidates = @('T', 'U', 'V', 'W', 'X', 'Y', 'Z')
    foreach ($letter in $candidates) {
        if (-not (Test-Path "${letter}:\")) {
            & subst "${letter}:" "$repoRoot"
            if ($LASTEXITCODE -eq 0 -and (Test-Path "${letter}:\ThoseIdles.slnx")) {
                $substDrive = "${letter}:"
                $buildRoot = "${letter}:"
                Write-Host "Usando caminho curto temporário $substDrive -> $repoRoot" -ForegroundColor Cyan
                break
            }
        }
    }
}

try {
    # 1. Publica o ThoseIdles.exe descomprimido (para manter RAM baixa em execução após extrair)
    $appProj = Join-Path $buildRoot "src\ThoseIdles\ThoseIdles.csproj"
    $appStage = Join-Path $stageDir "app"
    Write-Host "1/3 Compilando cliente ThoseIdles.exe..." -ForegroundColor Yellow

    & dotnet publish $appProj `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=false `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $appStage

    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar ThoseIdles (código $LASTEXITCODE)." }

    $stagedAppExe = Join-Path $appStage "ThoseIdles.exe"
    if (-not (Test-Path $stagedAppExe)) { throw "ThoseIdles.exe não encontrado em $stagedAppExe." }

    # 2. Empacota ThoseIdles.exe -> BundledApp.pak (8 bytes tamanho + 32 bytes SHA-256 + GZip)
    $pakPath = Join-Path $stageDir "BundledApp.pak"
    Write-Host "2/3 Compactando cliente em BundledApp.pak (com cabeçalho SHA-256)..." -ForegroundColor Yellow

    $appInfo = Get-Item $stagedAppExe
    $shaAlg = [System.Security.Cryptography.SHA256]::Create()
    try {
        $inHash = [System.IO.File]::OpenRead($stagedAppExe)
        try { $shaBytes = $shaAlg.ComputeHash($inHash) }
        finally { $inHash.Dispose() }
    }
    finally { $shaAlg.Dispose() }
    $lenBytes = [System.BitConverter]::GetBytes([int64]$appInfo.Length)
    if (-not [System.BitConverter]::IsLittleEndian) { [Array]::Reverse($lenBytes) }

    $outStream = [System.IO.File]::Create($pakPath)
    try {
        $outStream.Write($lenBytes, 0, 8)
        $outStream.Write($shaBytes, 0, 32)
        $gzStream = [System.IO.Compression.GZipStream]::new($outStream, [System.IO.Compression.CompressionLevel]::Optimal, $true)
        try {
            $inStream = [System.IO.File]::OpenRead($stagedAppExe)
            try { $inStream.CopyTo($gzStream) }
            finally { $inStream.Dispose() }
        }
        finally { $gzStream.Dispose() }
    }
    finally { $outStream.Dispose() }

    $pakMb = [math]::Round((Get-Item $pakPath).Length / 1MB, 1)
    Write-Host "   Pacote comprimido: $pakMb MB (de $([math]::Round($appInfo.Length / 1MB, 1)) MB)" -ForegroundColor DarkGray

    # 3. Publica SOMENTE o ThoseIdlesLauncher.exe levando o BundledApp.pak dentro dele
    $launcherProj = Join-Path $buildRoot "src\ThoseIdles.Launcher\ThoseIdles.Launcher.csproj"
    Write-Host "3/3 Publicando ThoseIdlesLauncher.exe único..." -ForegroundColor Yellow

    & dotnet publish $launcherProj `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        "-p:BundledAppPak=$pakPath" `
        -o $outFull

    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar ThoseIdles.Launcher (código $LASTEXITCODE)." }

    # Remove .pdb para deixar a pasta limpa só com o .exe da Release
    Get-ChildItem $outFull -Filter "*.pdb" | Remove-Item -Force -ErrorAction SilentlyContinue

    $launcherExe = Join-Path $outFull "ThoseIdlesLauncher.exe"
    if (-not (Test-Path $launcherExe)) { throw "Executável não gerado em $launcherExe." }

    if (-not $SkipSelfTest) {
        $testRoot = Join-Path $env:TEMP ("ThoseIdlesLauncher-test-" + [guid]::NewGuid().ToString("N").Substring(0, 8))
        $report = Join-Path $testRoot "report.json"
        Write-Host "Executando autoteste ponta a ponta (14 itens)..." -ForegroundColor Yellow
        try {
            $proc = Start-Process -FilePath $launcherExe -ArgumentList @("--data-root", $testRoot, "--selftest", $report) -Wait -PassThru
            if (-not (Test-Path $report)) {
                throw "Autoteste terminou (código $($proc.ExitCode)) sem gerar relatório JSON."
            }
            $jsonRaw = Get-Content $report -Raw
            Write-Host $jsonRaw
            $parsed = $jsonRaw | ConvertFrom-Json
            if ($proc.ExitCode -ne 0 -or -not $parsed.passed) {
                throw "Autoteste do Launcher falhou (código $($proc.ExitCode), falhas=$($parsed.failed))."
            }
            Write-Host "Autoteste aprovado ($($parsed.total)/$($parsed.total))!" -ForegroundColor Green
        }
        finally {
            if (Test-Path $testRoot) { Remove-Item -Recurse -Force $testRoot -ErrorAction SilentlyContinue }
        }
    }

    Write-Host "`nArquivo único pronto para Release em ${outFull}:" -ForegroundColor Green
    Get-ChildItem $outFull -File | ForEach-Object {
        $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $mb = [math]::Round($_.Length / 1MB, 1)
        Write-Host ("  {0,-28} {1,6} MB   SHA-256: {2}" -f $_.Name, $mb, $hash)
    }
}
finally {
    if ($substDrive) {
        & subst $substDrive /D | Out-Null
    }
    if (Test-Path $stageDir) {
        Remove-Item -Recurse -Force $stageDir -ErrorAction SilentlyContinue
    }
}
