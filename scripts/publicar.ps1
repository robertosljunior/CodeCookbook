<#
.SYNOPSIS
  Gera a pasta e o ZIP portáteis do CodeCookbook para Windows x64.
.DESCRIPTION
  Testa o núcleo e as receitas, publica em Release com o runtime incluído, acrescenta as licenças, confere o
  conteúdo, compacta, extrai em um caminho com espaço e acento e compara arquivo por arquivo.

  Tudo acontece em uma pasta temporária dentro de artifacts/. O pacote anterior só é trocado quando todas as
  conferências passam, e a pasta data/ de quem já usa artifacts/publish/CodeCookbook é preservada.

  Funciona no PowerShell 7 e no Windows PowerShell 5.1. Não publica nada na internet.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$raiz = Split-Path $PSScriptRoot -Parent
$artefatos = Join-Path $raiz 'artifacts'
$pastaFinal = Join-Path $artefatos 'publish\CodeCookbook'
$zipFinal = Join-Path $artefatos 'CodeCookbook-win-x64.zip'
$trabalho = Join-Path $artefatos ('trabalho-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$pasta = Join-Path $trabalho 'CodeCookbook'

function Write-Etapa([string]$Texto) { Write-Host "-> $Texto" }

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "Falhou: dotnet $($args -join ' ')" }
}

function Assert-Condicao([bool]$Condicao, [string]$Problema) {
    if (-not $Condicao) { throw $Problema }
}

# Get-FileHash some quando o PowerShell 5.1 herda os módulos de um terminal do PowerShell 7.
function Get-Sha256([string]$Caminho) {
    $algoritmo = [System.Security.Cryptography.SHA256]::Create()
    $arquivo = [System.IO.File]::OpenRead($Caminho)
    try { [BitConverter]::ToString($algoritmo.ComputeHash($arquivo)).Replace('-', '').ToLowerInvariant() }
    finally { $arquivo.Dispose(); $algoritmo.Dispose() }
}

# Caminhos relativos com barra normal, em ordem estável.
function Get-Conteudo([string]$Base) {
    $inicio = (Get-Item -LiteralPath $Base).FullName.TrimEnd('\').Length + 1
    Get-ChildItem -LiteralPath $Base -Recurse -File -Force | ForEach-Object {
        [pscustomobject]@{ Nome = $_.FullName.Substring($inicio).Replace('\', '/'); Caminho = $_.FullName; Bytes = $_.Length }
    } | Sort-Object Nome
}

function Assert-ProgramaFechado {
    $executavel = Join-Path $pastaFinal 'CodeCookbook.exe'
    if (-not (Test-Path -LiteralPath $executavel)) { return }
    try { [System.IO.File]::Open($executavel, 'Open', 'ReadWrite', 'None').Dispose() }
    catch { throw "O CodeCookbook está aberto a partir de $pastaFinal. Use Sair no ícone da bandeja e rode de novo." }
}

function Add-Licencas {
    $pacotes = (& dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
    $runtime = Join-Path $pacotes "microsoft.netcore.app.runtime.win-x64\$patch"
    $desktop = Join-Path $pacotes "microsoft.windowsdesktop.app.runtime.win-x64\$patch"
    $destino = Join-Path $pasta 'licencas'
    New-Item -ItemType Directory -Path $destino | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'licencas\*') $destino
    Copy-Item (Join-Path (Split-Path (Get-Command dotnet).Source) 'LICENSE.txt') (Join-Path $destino 'dotnet-library-license.txt')
    Copy-Item (Join-Path $runtime 'LICENSE.TXT') (Join-Path $destino 'dotnet-runtime-license.txt')
    Copy-Item (Join-Path $runtime 'THIRD-PARTY-NOTICES.TXT') (Join-Path $destino 'dotnet-runtime-third-party-notices.txt')
    Copy-Item (Join-Path $desktop 'LICENSE') (Join-Path $destino 'dotnet-windowsdesktop-license.txt')
}

function Assert-Pacote {
    $arquivos = @(Get-Conteudo $pasta)
    $nomes = $arquivos | ForEach-Object { $_.Nome }

    # O runtime que vai junto precisa ser o patch escolhido, e não o que veio com o SDK desta máquina.
    $configuracao = Get-Content -LiteralPath (Join-Path $pasta 'CodeCookbook.runtimeconfig.json') -Raw | ConvertFrom-Json
    foreach ($framework in $configuracao.runtimeOptions.includedFrameworks) {
        Assert-Condicao ($framework.version -eq $patch) "Runtime publicado: $($framework.name) $($framework.version). Esperado: $patch."
    }

    # As receitas do pacote são exatamente as do repositório, que acabaram de ser testadas.
    $origem = @(Get-Conteudo (Join-Path $raiz 'catalog'))
    $publicadas = @($arquivos | Where-Object { $_.Nome -like 'catalog/*' })
    Assert-Condicao ($origem.Count -gt 0 -and $origem.Count -eq $publicadas.Count) "Receitas no repositório: $($origem.Count). No pacote: $($publicadas.Count)."
    foreach ($receita in $origem) {
        $copia = Join-Path $pasta "catalog\$($receita.Nome)"
        Assert-Condicao ((Get-Sha256 $receita.Caminho) -eq (Get-Sha256 $copia)) "A receita $($receita.Nome) difere da original."
    }

    foreach ($obrigatorio in 'CodeCookbook.exe', 'LICENSE', 'licencas/LEIA-ME.txt', 'coreclr.dll', 'wpfgfx_cor3.dll', 'pt-BR/PresentationCore.resources.dll') {
        Assert-Condicao ($nomes -contains $obrigatorio) "Falta $obrigatorio no pacote."
    }

    $indevidos = @($nomes | Where-Object { $_ -match '^data/|\.(pdb|cs|xaml|csproj|user|log|env|pfx)$|^CodeCookbook\.(Tests|Acceptance|.+\.Tests)\.|^xunit|TransactSql' })
    Assert-Condicao ($indevidos.Count -eq 0) "Arquivos que não pertencem ao pacote: $($indevidos -join ', ')"

    # Caminhos desta máquina, que incluem o nome da conta, não podem ir dentro dos arquivos gerados aqui.
    $pessoais = @($env:USERPROFILE, $raiz)
    foreach ($arquivo in $arquivos | Where-Object { $_.Nome -match '^CodeCookbook|^catalog/|^licencas/|^LICENSE$' }) {
        $bytes = [System.IO.File]::ReadAllBytes($arquivo.Caminho)
        foreach ($texto in [System.Text.Encoding]::UTF8.GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes)) {
            foreach ($pessoal in $pessoais) {
                Assert-Condicao ($texto.IndexOf($pessoal, [StringComparison]::OrdinalIgnoreCase) -lt 0) "$($arquivo.Nome) contém um caminho desta máquina."
            }
        }
    }
}

function New-Zip([string]$Destino) {
    $zip = [System.IO.Compression.ZipFile]::Open($Destino, 'Create')
    try {
        foreach ($arquivo in Get-Conteudo $pasta) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $arquivo.Caminho, "CodeCookbook/$($arquivo.Nome)", 'Optimal')
        }
    }
    finally { $zip.Dispose() }
}

function Assert-Extracao([string]$Zip) {
    $destino = Join-Path $trabalho 'Extração com espaço'
    [System.IO.Compression.ZipFile]::ExtractToDirectory($Zip, $destino)
    $esperados = @(Get-Conteudo $pasta)
    $extraidos = @(Get-Conteudo (Join-Path $destino 'CodeCookbook'))
    Assert-Condicao ($esperados.Count -eq $extraidos.Count) "O ZIP devolveu $($extraidos.Count) arquivos, mas a pasta tem $($esperados.Count)."
    for ($i = 0; $i -lt $esperados.Count; $i++) {
        $igual = $esperados[$i].Nome -eq $extraidos[$i].Nome -and
            (Get-Sha256 $esperados[$i].Caminho) -eq (Get-Sha256 $extraidos[$i].Caminho)
        Assert-Condicao $igual "O arquivo $($esperados[$i].Nome) mudou ao extrair."
    }
}

# Troca os arquivos do programa e deixa data/ como está, igual à atualização manual descrita no README.
function Update-PastaFinal {
    New-Item -ItemType Directory -Force -Path $pastaFinal | Out-Null
    Get-ChildItem -LiteralPath $pastaFinal -Force | Where-Object { $_.Name -ne 'data' } | Remove-Item -Recurse -Force
    Get-ChildItem -LiteralPath $pasta -Force | Move-Item -Destination $pastaFinal
}

$patch = ([xml](Get-Content -LiteralPath (Join-Path $raiz 'Directory.Build.props') -Raw)).SelectSingleNode('//RuntimeFrameworkVersion').InnerText
Assert-ProgramaFechado
New-Item -ItemType Directory -Path $trabalho | Out-Null
try {
    Write-Etapa 'Testando o núcleo, as receitas e os casos de busca'
    Invoke-Dotnet run --project (Join-Path $raiz 'tests\CodeCookbook.Core.Tests') -c Release

    Write-Etapa "Publicando com o .NET $patch"
    # Mapeia os caminhos de compilação para que o pacote não grave a pasta do checkout.
    Invoke-Dotnet publish (Join-Path $raiz 'src\CodeCookbook.Windows\CodeCookbook.Windows.csproj') -c Release -r win-x64 --self-contained true `
        '-p:ContinuousIntegrationBuild=true' "-p:PathMap=$raiz=/_/src" `
        '-p:PublishTrimmed=false' '-p:DebugType=none' '-p:DebugSymbols=false' -o $pasta --nologo -v minimal
    Add-Licencas

    Write-Etapa 'Conferindo runtime, receitas, licenças e dados pessoais'
    Assert-Pacote

    Write-Etapa 'Compactando e testando a extração'
    $zip = Join-Path $trabalho 'CodeCookbook-win-x64.zip'
    New-Zip $zip
    Assert-Extracao $zip

    $total = (Get-Conteudo $pasta | Measure-Object Bytes -Sum)
    Update-PastaFinal
    Move-Item -LiteralPath $zip -Destination $zipFinal -Force
    $hash = Get-Sha256 $zipFinal
    [System.IO.File]::WriteAllText("$zipFinal.sha256", "$hash  CodeCookbook-win-x64.zip`n")

    Write-Host ''
    Write-Host "Executável  $(Join-Path $pastaFinal 'CodeCookbook.exe')"
    Write-Host "ZIP         $zipFinal"
    Write-Host "SHA-256     $hash"
    Write-Host ('Tamanho     {0:N1} MB na pasta ({1} arquivos), {2:N1} MB no ZIP' -f ($total.Sum / 1MB), $total.Count, ((Get-Item -LiteralPath $zipFinal).Length / 1MB))
}
finally {
    Remove-Item -LiteralPath $trabalho -Recurse -Force -ErrorAction SilentlyContinue
}
