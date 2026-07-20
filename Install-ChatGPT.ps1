[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^tunnel_[a-f0-9]{32}$')]
    [string]$TunnelId,

    [Parameter(Mandatory = $true)]
    [string]$RuntimeKeyFile,

    [string]$ServerExecutable = (Join-Path $PSScriptRoot 'dist\win-x64\Win10DesktopMcp.exe'),
    [string]$Alias = 'computer-use-fix-chatgpt'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $RuntimeKeyFile -PathType Leaf)) {
    throw "Runtime API key file was not found: $RuntimeKeyFile"
}
if ((Get-Item -LiteralPath $RuntimeKeyFile).Length -eq 0) {
    throw 'Runtime API key file is empty.'
}
if (-not (Test-Path -LiteralPath $ServerExecutable -PathType Leaf)) {
    throw "Win10DesktopMcp executable was not found: $ServerExecutable"
}

$tunnelInstallDir = Join-Path $env:LOCALAPPDATA 'Programs\OpenAI\tunnel-client'
$tunnelExe = Join-Path $tunnelInstallDir 'tunnel-client.exe'

if (-not (Test-Path -LiteralPath $tunnelExe)) {
    $release = Invoke-RestMethod -Uri 'https://api.github.com/repos/openai/tunnel-client/releases/latest'
    $asset = $release.assets | Where-Object name -Match 'windows-amd64\.zip$' | Select-Object -First 1
    $sumsAsset = $release.assets | Where-Object name -EQ 'SHA256SUMS.txt' | Select-Object -First 1
    if (-not $asset -or -not $sumsAsset) {
        throw 'The latest openai/tunnel-client release does not contain the expected Windows assets.'
    }

    $tempRoot = Join-Path $env:TEMP ("tunnel-client-" + [guid]::NewGuid().ToString('N'))
    $archive = Join-Path $tempRoot $asset.name
    $sums = Join-Path $tempRoot 'SHA256SUMS.txt'
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
    try {
        Invoke-WebRequest -UseBasicParsing $asset.browser_download_url -OutFile $archive
        Invoke-WebRequest -UseBasicParsing $sumsAsset.browser_download_url -OutFile $sums
        $expected = ((Get-Content -LiteralPath $sums | Where-Object { $_ -match [regex]::Escape($asset.name) }) -split '\s+')[0]
        $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash
        if (-not $expected -or $actual -ne $expected) {
            throw 'tunnel-client SHA-256 verification failed.'
        }

        New-Item -ItemType Directory -Path $tunnelInstallDir -Force | Out-Null
        Expand-Archive -LiteralPath $archive -DestinationPath $tempRoot -Force
        $downloadedExe = Get-ChildItem -LiteralPath $tempRoot -Recurse -Filter tunnel-client.exe | Select-Object -First 1
        if (-not $downloadedExe) { throw 'tunnel-client.exe was not found in the release archive.' }
        Copy-Item -LiteralPath $downloadedExe.FullName -Destination $tunnelExe -Force
    }
    finally {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$programDir = Join-Path $env:LOCALAPPDATA 'Programs\Win10DesktopMcp\ChatGPT'
$installedServer = Join-Path $programDir 'Win10DesktopMcp.exe'
$secretDir = Join-Path $env:LOCALAPPDATA 'OpenAI\tunnel-client\secrets'
$secretFile = Join-Path $secretDir "$Alias.key"
$profileDir = Join-Path $env:APPDATA 'tunnel-client'

New-Item -ItemType Directory -Path $programDir, $secretDir, $profileDir -Force | Out-Null
Copy-Item -LiteralPath $ServerExecutable -Destination $installedServer -Force
Copy-Item -LiteralPath $RuntimeKeyFile -Destination $secretFile -Force

$directoryRule = "${env:USERNAME}:(OI)(CI)F"
$fileRule = "${env:USERNAME}:F"
& icacls.exe $secretDir /inheritance:r /grant:r $directoryRule 'SYSTEM:(OI)(CI)F' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Could not secure the tunnel secret directory.' }
& icacls.exe $secretFile /inheritance:r /grant:r $fileRule 'SYSTEM:F' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Could not secure the runtime API key file.' }

$serverRef = $installedServer.Replace('\', '/')
$secretRef = $secretFile.Replace('\', '/')
& $tunnelExe runtimes connect --alias $Alias --profile $Alias --profile-dir $profileDir `
    --tunnel-id $TunnelId --runtime-api-key "file:$secretRef" --mcp-command $serverRef | Out-Host

$status = & $tunnelExe runtimes status $Alias --json | ConvertFrom-Json
if (-not $status.process_running -or -not $status.healthy -or -not $status.ready) {
    throw "Tunnel runtime is not ready. Run: tunnel-client doctor --profile $Alias --profile-dir `"$profileDir`" --explain"
}

$taskName = 'Win10DesktopMcp ChatGPT Tunnel'
$taskArgs = "run --profile-dir `"$profileDir`" --profile $Alias"
$action = New-ScheduledTaskAction -Execute $tunnelExe -Argument $taskArgs -WorkingDirectory $tunnelInstallDir
$trigger = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"
$principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -RestartCount 5 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal `
    -Settings $settings -Description 'Starts OpenAI Secure MCP Tunnel for Win10DesktopMcp at user logon.' -Force | Out-Null

Write-Host "Win10DesktopMcp ChatGPT runtime is ready."
Write-Host "Alias: $Alias"
Write-Host "Tunnel: $TunnelId"
Write-Host "Local status UI: $($status.ui_url)"
Write-Host 'The API key value was not printed or placed in process arguments.'
