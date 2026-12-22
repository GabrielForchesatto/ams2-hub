# Compila e troca só o app pedido, com os outros ligados. O servidor dedicado nunca é tocado.
#   .\compilar.ps1 voz              troca só o Expulsar por voz (também: monitor, rede, incidentes, resultados, hub)
#   .\compilar.ps1 tudo             troca todos, um de cada vez
# Se o app estava ouvindo ou gravando, ele volta ligado. As telas (web\*.html) não precisam disto: basta recarregar a janela.
param([ValidateSet('hub', 'voz', 'monitor', 'rede', 'incidentes', 'resultados', 'tudo')][string[]]$Partes = 'tudo', [string]$Destino = $PSScriptRoot, [int]$Porta = 8793)
$ErrorActionPreference = 'Stop'
(Get-Process -Id $PID).PriorityClass = 'BelowNormal' # compilar durante uma corrida não pode disputar com o jogo
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$ordem = 'voz', 'monitor', 'rede', 'incidentes', 'resultados', 'hub'
if ($Partes -contains 'tudo') { $Partes = $ordem }
$desvio = @{ voz = 2; monitor = 3; rede = 4; incidentes = 5; resultados = 6 }
$arquivo = @{ hub = 'AMS2Hub.exe'; voz = 'partes\AMS2Hub-Voz.exe'; monitor = 'partes\AMS2Hub-MonitorServidor.exe'; rede = 'partes\AMS2Hub-MonitorRede.exe'; incidentes = 'partes\AMS2Hub-Incidentes.exe'; resultados = 'partes\AMS2Hub-Resultados.exe' }
$temp = Join-Path $env:TEMP ('AMS2Hub-' + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $temp | Out-Null

function Invoke-Csc([string]$Saida, [string[]]$Pastas, [string[]]$Extra) {
    $fontes = $Pastas | ForEach-Object { Get-ChildItem "$PSScriptRoot\src\$_\*.cs" } | ForEach-Object { $_.FullName }
    & $csc /nologo /optimize+ /platform:x64 /codepage:65001 /target:winexe /nowarn:0649 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll "/win32icon:$PSScriptRoot\web\icone.ico" "/out:$Saida" @Extra @fontes | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "A compilação falhou: $(Split-Path $Saida -Leaf). Nada foi trocado." }
}
function New-Parte([string]$p) {
    $s = Join-Path $temp "$p.exe"
    switch ($p) {
        'hub' { Invoke-Csc $s 'comum', 'hub' "/main:Principal", "/resource:$PSScriptRoot\web\icone.ico,icone.ico" }
        'voz' { $fala = Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Speech\*\System.Speech.dll" | Select-Object -First 1 -ExpandProperty FullName; Invoke-Csc $s 'comum', 'voz' "/main:AppVoz", "/r:$fala" }
        'monitor' { Invoke-Csc $s 'comum', 'monitor' "/main:AppMonitor" }
        'rede' { Invoke-Csc $s 'comum', 'rede' "/main:AppRede" }
        'incidentes' { Invoke-Csc $s 'comum', 'incidentes' "/main:AppIncidentes" }
        'resultados' { Invoke-Csc $s 'comum', 'resultados' "/main:AppResultados", "/resource:$PSScriptRoot\src\resultados\pistas.json,pistas.json", "/resource:$PSScriptRoot\src\resultados\carros.json,carros.json" }
    }
    $s
}

$arqChave = "$env:LOCALAPPDATA\AMS2Hub\chave-$Porta.txt"
$chave = if (Test-Path $arqChave) { (Get-Content $arqChave -Raw).Trim() } else { '' }
function Send-Pedido([int]$porta, [string]$caminho, [string]$metodo = 'GET') {
    $a = @{ Uri = "http://localhost:$porta$caminho"; Method = $metodo; Headers = @{ 'X-Hub' = $chave }; TimeoutSec = 30; UseBasicParsing = $true }
    if ($metodo -eq 'POST') { $a.Body = '{}' }
    Invoke-RestMethod @a
}
function Install-Parte([string]$p, [string]$novo) {
    $alvo = Join-Path $Destino $arquivo[$p]; New-Item -ItemType Directory -Force (Split-Path $alvo) | Out-Null
    $pr = Get-CimInstance Win32_Process -Filter "Name='$(Split-Path $alvo -Leaf)'" | Where-Object { $_.ExecutablePath -eq $alvo } | Select-Object -First 1
    $on = $false; $args0 = ''
    if ($pr) {
        $args0 = ($pr.CommandLine -replace '^\s*("[^"]*"|\S+)\s*', '').Trim(); $pt = if ($args0 -match '--porta (\d+)') { [int]$Matches[1] } else { 8793 }
        if ($pt -ne $Porta) { throw "$p está aberto em outra porta ($pt). Nada foi trocado." }
        if ($p -eq 'hub') { Send-Pedido $Porta '/hub/fechar' 'POST' | Out-Null }
        else { $on = [bool](Send-Pedido ($Porta + $desvio[$p]) '/estado').on; Send-Pedido ($Porta + $desvio[$p]) '/sair' 'POST' | Out-Null }
        try { Wait-Process -Id $pr.ProcessId -Timeout 15 -ErrorAction Stop } catch [Microsoft.PowerShell.Commands.ProcessCommandException] { }
        if (Get-Process -Id $pr.ProcessId -ErrorAction SilentlyContinue) { throw "$p não fechou. Nada foi trocado." }
    }
    for ($i = 0; ; $i++) { try { Copy-Item $novo $alvo -Force; break } catch { if ($i -ge 20) { throw }; Start-Sleep -Milliseconds 200 } }
    if ($pr) {
        if ($p -eq 'hub') { foreach ($x in '--sem-janela', '--continua') { if ($args0 -notmatch $x) { $args0 = "$args0 $x".Trim() } } } # a janela aberta volta sozinha
        if ($args0) { Start-Process $alvo -ArgumentList $args0 } else { Start-Process $alvo }
        if ($on) { for ($i = 0; ; $i++) { try { Send-Pedido ($Porta + $desvio[$p]) '/ligar' 'POST' | Out-Null; break } catch { if ($i -ge 40) { throw }; Start-Sleep -Milliseconds 250 } } }
    }
    "$p trocado" + $(if (-not $pr) { ' (estava fechado)' } elseif ($on) { ' e ligado de novo' } else { ' e reaberto' })
}

try {
    # Compila tudo antes de trocar: se algo não compilar, o que está aberto continua como está.
    $prontos = [ordered]@{}; foreach ($p in $ordem | Where-Object { $Partes -contains $_ }) { $prontos[$p] = New-Parte $p }
    foreach ($p in $prontos.Keys) { Install-Parte $p $prontos[$p] }
}
finally { Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue }
