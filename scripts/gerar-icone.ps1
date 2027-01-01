<#
.SYNOPSIS
  Desenha o ícone do CodeCookbook em todos os tamanhos usados pelo Windows.
.DESCRIPTION
  O desenho é próprio: um livro com lombada e um par de chaves. Cada tamanho é redesenhado, não reduzido,
  para continuar legível a 16 px na bandeja.
#>
[CmdletBinding()]
param([string]$Destino = (Join-Path $PSScriptRoot '..\src\CodeCookbook.Windows\Assets\CodeCookbook.ico'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-Desenho([int]$Lado) {
    $bitmap = [System.Drawing.Bitmap]::new($Lado, $Lado, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $u = $Lado / 32.0

    # Capa
    $margem = if ($Lado -le 24) { 0.5 } else { 1.5 * $u }
    $raio = 7 * $u
    $x = $margem; $y = $margem; $w = $Lado - 2 * $margem; $d = 2 * $raio
    $capa = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $capa.AddArc($x, $y, $d, $d, 180, 90)
    $capa.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $capa.AddArc($x + $w - $d, $y + $w - $d, $d, $d, 0, 90)
    $capa.AddArc($x, $y + $w - $d, $d, $d, 90, 90)
    $capa.CloseFigure()
    $area = [System.Drawing.RectangleF]::new($x, $y, $w, $w)
    $fundo = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        $area, [System.Drawing.ColorTranslator]::FromHtml('#19A577'), [System.Drawing.ColorTranslator]::FromHtml('#0A6447'), 60)
    $g.FillPath($fundo, $capa)

    # Lombada
    $g.SetClip($capa)
    $lombada = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(70, 0, 30, 20))
    $g.FillRectangle($lombada, [single]$x, [single]$y, [single](4.6 * $u), [single]$w)
    $g.ResetClip()

    # Chaves
    $traco = if ($Lado -le 20) { 3.4 * $u } elseif ($Lado -le 32) { 2.9 * $u } else { 2.5 * $u }
    $caneta = [System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml('#F4FFFA'), [single]$traco)
    $caneta.StartCap = 'Round'; $caneta.EndCap = 'Round'; $caneta.LineJoin = 'Round'
    foreach ($lado2 in @(1, -1)) {
        $cx = 17.6 * $u
        $p = { param($dx, $py) [System.Drawing.PointF]::new([single]($cx + $lado2 * $dx * $u), [single]($py * $u)) }
        $chave = [System.Drawing.Drawing2D.GraphicsPath]::new()
        $chave.AddBezier((& $p -2.9 8.6), (& $p -6.2 8.6), (& $p -5.2 10.8), (& $p -5.2 12.8))
        $chave.AddBezier((& $p -5.2 12.8), (& $p -5.2 15.0), (& $p -6.0 15.8), (& $p -7.8 16.0))
        $chave.AddBezier((& $p -7.8 16.0), (& $p -6.0 16.2), (& $p -5.2 17.0), (& $p -5.2 19.2))
        $chave.AddBezier((& $p -5.2 19.2), (& $p -5.2 21.2), (& $p -6.2 23.4), (& $p -2.9 23.4))
        $g.DrawPath($caneta, $chave)
    }
    $g.Dispose()
    return $bitmap
}

function ConvertTo-Quadro([System.Drawing.Bitmap]$Bitmap) {
    $memoria = [System.IO.MemoryStream]::new()
    if ($Bitmap.Width -ge 256) {
        $Bitmap.Save($memoria, [System.Drawing.Imaging.ImageFormat]::Png)
        return , $memoria.ToArray()
    }

    # Até 64 px usa BMP com máscara, aceito por todas as APIs de ícone do Windows.
    $n = $Bitmap.Width
    $escritor = [System.IO.BinaryWriter]::new($memoria)
    $escritor.Write([int]40); $escritor.Write([int]$n); $escritor.Write([int]($n * 2))
    $escritor.Write([int16]1); $escritor.Write([int16]32); $escritor.Write([int]0)
    $escritor.Write([int]($n * $n * 4)); 1..4 | ForEach-Object { $escritor.Write([int]0) }
    for ($linha = $n - 1; $linha -ge 0; $linha--) {
        for ($coluna = 0; $coluna -lt $n; $coluna++) { $escritor.Write([int]$Bitmap.GetPixel($coluna, $linha).ToArgb()) }
    }
    $mascara = [int]([math]::Ceiling($n / 32.0) * 4)
    $escritor.Write([byte[]]::new($mascara * $n))
    $escritor.Flush()
    return , $memoria.ToArray()
}

$lados = 16, 20, 24, 32, 40, 48, 64, 256
$quadros = @()
foreach ($n in $lados) {
    $bitmap = New-Desenho $n
    $quadros += , (ConvertTo-Quadro $bitmap)
    $bitmap.Dispose()
}

$saida = [System.IO.MemoryStream]::new()
$w = [System.IO.BinaryWriter]::new($saida)
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$lados.Count)
$posicao = 6 + 16 * $lados.Count
for ($i = 0; $i -lt $lados.Count; $i++) {
    $byteLado = [byte]($lados[$i] % 256)
    $w.Write($byteLado); $w.Write($byteLado); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$quadros[$i].Length); $w.Write([int]$posicao)
    $posicao += $quadros[$i].Length
}
foreach ($q in $quadros) { $w.Write([byte[]]$q) }
$w.Flush()
[System.IO.File]::WriteAllBytes([System.IO.Path]::GetFullPath($Destino), $saida.ToArray())
Write-Output "Ícone gravado em $([System.IO.Path]::GetFullPath($Destino)) ($($saida.Length) bytes)"
