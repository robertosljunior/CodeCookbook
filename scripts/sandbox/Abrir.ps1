# Gere o .wsb na máquina em que o kit foi extraído. Só a pasta vazia de evidências recebe escrita.
[CmdletBinding()]
param([switch]$SomenteGerar)

$ErrorActionPreference = 'Stop'
$entrada = Join-Path $PSScriptRoot 'entrada'
foreach ($item in 'Testar.ps1', 'commit.txt', 'CodeCookbook-win-x64.zip', 'CodeCookbook-win-x64.zip.sha256', 'teste\CodeCookbook.Acceptance.exe', 'teste\CodeCookbook.slnx', 'teste\docs\exemplos\duplicadas.json') {
    if (-not (Test-Path -LiteralPath (Join-Path $entrada $item) -PathType Leaf)) { throw "Kit incompleto. Falta $item." }
}
$saida = Join-Path $PSScriptRoot ('evidencias-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $saida | Out-Null
$arquivo = Join-Path $PSScriptRoot 'CodeCookbook.wsb'
$xml = @"
<Configuration>
  <Networking>Disable</Networking>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>$([Security.SecurityElement]::Escape($entrada))</HostFolder>
      <SandboxFolder>C:\Entrada</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>$([Security.SecurityElement]::Escape($saida))</HostFolder>
      <SandboxFolder>C:\Evidencias</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>powershell.exe -NoProfile -NoExit -ExecutionPolicy Bypass -File C:\Entrada\Testar.ps1</Command>
  </LogonCommand>
</Configuration>
"@
[void]([xml]$xml)
Set-Content -LiteralPath $arquivo -Value $xml -Encoding UTF8
Write-Host "Evidências em $saida"
if (-not $SomenteGerar) { Start-Process -FilePath $arquivo }
