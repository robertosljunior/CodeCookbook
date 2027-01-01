# Executar somente dentro do Windows Sandbox. A pasta de entrada é montada como somente leitura.
$ErrorActionPreference = 'Stop'
$destino = 'C:\Evidencias'
$registro = Join-Path $destino 'ambiente.txt'
function Registrar([string]$Texto) {
    Add-Content -LiteralPath $registro -Value $Texto -Encoding UTF8
    Write-Host $Texto
}
try {
    Registrar ("Data UTC: " + [DateTime]::UtcNow.ToString('o'))
    Registrar ("Commit: " + (Get-Content -LiteralPath "$PSScriptRoot\commit.txt" -Raw).Trim())
    Registrar ("Windows: " + (Get-CimInstance Win32_OperatingSystem).Version)
    $ativas = @([Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() | Where-Object {
        $_.NetworkInterfaceType -ne 'Loopback' -and $_.OperationalStatus -eq 'Up'
    })
    Registrar ("Interfaces ativas exceto loopback: " + $ativas.Count)
    if ($ativas.Count -gt 0) { throw 'Há rede ativa. Revise a configuração do Sandbox.' }

    $dotnet = @(Get-Command dotnet.exe -ErrorAction SilentlyContinue)
    $locais = @($env:ProgramFiles, [Environment]::GetFolderPath('ProgramFilesX86'), $env:LOCALAPPDATA)
    $instalado = @($locais | Where-Object { $_ -and (Test-Path -LiteralPath (Join-Path $_ 'dotnet\dotnet.exe')) })
    Registrar ("dotnet.exe no PATH ou nos locais padrão: " + ($dotnet.Count + $instalado.Count -gt 0))
    if ($dotnet.Count + $instalado.Count -gt 0) { throw 'Use uma imagem limpa sem instalação do .NET moderno.' }

    $zip = Join-Path $PSScriptRoot 'CodeCookbook-win-x64.zip'
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    Registrar "SHA-256 do ZIP: $hash"
    if ($hash -ne ((Get-Content -LiteralPath "$zip.sha256" -Raw).Trim() -split '\s+')[0]) { throw 'SHA-256 divergente.' }
    $pasta = Join-Path $env:TEMP 'Validação portátil'
    Expand-Archive -LiteralPath $zip -DestinationPath $pasta
    $app = Join-Path $pasta 'CodeCookbook'
    if (Test-Path -LiteralPath "$app\data") { throw 'O ZIP contém dados pessoais.' }
    $log = Join-Path $destino 'interface.txt'
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    & "$PSScriptRoot\teste\CodeCookbook.Acceptance.exe" interface $app $destino | Tee-Object -FilePath $log
    if ($LASTEXITCODE -ne 0) { throw "O roteiro terminou com código $LASTEXITCODE." }
    if (-not (Select-String -LiteralPath $log -Pattern '^\d+ aprovados, 0 com falha,' -Quiet)) { throw 'Falta o resumo do roteiro.' }
    Registrar 'Roteiro concluído. Confira os passos pulados em interface.txt antes de registrar o aceite.'
}
catch {
    Registrar ("FALHA: " + $_.Exception.Message)
    throw
}
