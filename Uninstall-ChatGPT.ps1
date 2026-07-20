[CmdletBinding()]
param(
    [string]$Alias = 'computer-use-fix-chatgpt',
    [switch]$RemoveSecret
)

$ErrorActionPreference = 'Stop'
$tunnelExe = Join-Path $env:LOCALAPPDATA 'Programs\OpenAI\tunnel-client\tunnel-client.exe'

if (Test-Path -LiteralPath $tunnelExe) {
    & $tunnelExe runtimes stop $Alias 2>$null | Out-Host
}

Unregister-ScheduledTask -TaskName 'Win10DesktopMcp ChatGPT Tunnel' -Confirm:$false -ErrorAction SilentlyContinue

if ($RemoveSecret) {
    $secretFile = Join-Path $env:LOCALAPPDATA "OpenAI\tunnel-client\secrets\$Alias.key"
    Remove-Item -LiteralPath $secretFile -Force -ErrorAction SilentlyContinue
}

Write-Host 'ChatGPT tunnel runtime and autostart were disabled.'
Write-Host 'The ChatGPT app and OpenAI-hosted tunnel were not deleted.'
