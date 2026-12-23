# Testa ler e gravar o server.cfg com arquivos inventados (~5 s). Não abre o hub nem o servidor.
#   .\rodar.ps1 -Servidor "C:\...\Automobilista 2 - Dedicated Server"   repete numa cópia da configuração de verdade, sem mostrar valores
param([string]$Servidor)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path "$PSScriptRoot\..\..\..").Path; $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $env:TEMP ('AMS2Hub-teste-' + [guid]::NewGuid().ToString('N') + '.exe')
try {
    & $csc /nologo /codepage:65001 /target:exe /nowarn:0649 /main:Testes /r:System.Web.Extensions.dll "/out:$exe" "$raiz\src\hub\Cfg.cs" "$raiz\src\hub\Configuracao.cs" "$raiz\src\comum\Parte.cs" "$raiz\src\comum\ListaAddons.cs" "$PSScriptRoot\Testes.cs"
    if ($LASTEXITCODE -ne 0) { throw 'A compilação falhou.' }
    $a = @('--aqui', $PSScriptRoot, '--web', "$raiz\web"); if ($Servidor) { $a += '--servidor', $Servidor }
    [Console]::OutputEncoding = [Text.Encoding]::UTF8; & $exe @a
}
finally { Remove-Item $exe -ErrorAction SilentlyContinue }
