# Abre o AMS2 Hub com dados de exemplo e um servidor de mentira. Não usa o servidor dedicado, a Steam nem os seus dados.
# Precisa do hub já compilado (compilar.ps1) ou do pacote pronto da página de Releases.
#   exemplo\experimentar.ps1               copia tudo para uma pasta temporária e abre a janela
#   exemplo\experimentar.ps1 -Hub <pasta>  usa um AMS2Hub.exe que está em outra pasta
param([string]$Hub = (Split-Path $PSScriptRoot -Parent), [string]$Pasta = (Join-Path $env:TEMP 'AMS2Hub-exemplo'), [int]$Porta = 8799, [switch]$SemJanela)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $Hub 'AMS2Hub.exe'
if (-not (Test-Path $exe)) { throw "Falta o AMS2Hub.exe em $Hub. Rode compilar.ps1 antes." }
$srv = Join-Path $Pasta 'servidor'
New-Item -ItemType Directory -Force "$srv\lua", "$Pasta\voz" | Out-Null
Copy-Item "$PSScriptRoot\servidor\*" $srv -Recurse -Force
Copy-Item "$PSScriptRoot\dados" $Pasta -Recurse -Force
Copy-Item "$(Split-Path $PSScriptRoot -Parent)\lua\*" "$srv\lua" -Recurse -Force
# O sms_stats vem com o servidor dedicado da Reiza e não está neste projeto: aqui basta um arquivo com o nome dele, para experimentar o botão de ativar.
New-Item -ItemType Directory -Force "$srv\lua\sms_stats" | Out-Null; [IO.File]::WriteAllText("$srv\lua\sms_stats\sms_stats.lua", "-- arquivo de mentira`n"); [IO.File]::WriteAllText("$srv\lua\sms_stats\sms_stats_default_config.json", "version : 2`nconfig : {`n`t`"history_length`" : 50,`n`t`"track_events`" : false,`n`t`"track_results`" : true,`n}`n")
if (Test-Path "$Hub\voz\modelo") { Copy-Item "$Hub\voz\modelo", "$Hub\voz\*.dll" "$Pasta\voz" -Recurse -Force } # sem o Vosk, só a tela da voz fica de fora
$u = New-Object Text.UTF8Encoding($true)
[IO.File]::WriteAllText("$Pasta\voz\config.ini", "[geral]`r`npasta_servidor=$srv`r`nativacao=claude`r`nverbos=expulsar, expulsa, expulse`r`nprotegidos=Organizador`r`n`r`n[apelidos]`r`nbravo = xX_Br4b0`r`n", $u)
[IO.File]::WriteAllText("$Pasta\hub.json", '{"voz":false,"monitor":false,"rede":false}') # nada liga sozinho no exemplo
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /optimize+ /codepage:65001 /r:System.Core.dll "/out:$srv\ServidorFalso.exe" "$PSScriptRoot\ServidorFalso.cs"
if ($LASTEXITCODE -ne 0) { throw 'O servidor de exemplo não compilou.' }
$a = @('--pasta', "`"$Pasta`"", '--porta', $Porta, '--servidor', "`"$srv`"", '--exe-servidor', 'ServidorFalso')
if ($SemJanela) { $a += '--sem-janela' }
Start-Process $exe -ArgumentList $a
"Aberto em http://localhost:$Porta/ com os dados de $Pasta"
