[CmdletBinding(SupportsShouldProcess)]
param(
    [string] $ConfigPath = (Join-Path $env:USERPROFILE '.codex\config.toml'),
    [ValidatePattern('^[A-Za-z0-9_-]+$')]
    [string] $ServerName = 'computer_use_fix',
    [switch] $DisableInput
)

$ErrorActionPreference = 'Stop'
$exeCandidates = @(
    (Join-Path $PSScriptRoot 'dist\win-x64\Win10DesktopMcp.exe'),
    (Join-Path $PSScriptRoot 'win-x64\Win10DesktopMcp.exe'),
    (Join-Path $PSScriptRoot 'Win10DesktopMcp.exe')
)
$exe = $exeCandidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $exe) {
    throw "Published server not found. Extract the release archive or run .\Publish.ps1 first."
}

$configDirectory = Split-Path -Parent $ConfigPath
if (-not (Test-Path -LiteralPath $configDirectory)) {
    New-Item -ItemType Directory -Path $configDirectory -Force | Out-Null
}

$existing = if (Test-Path -LiteralPath $ConfigPath) {
    Get-Content -LiteralPath $ConfigPath -Raw
} else {
    ''
}

# Replace this server's complete contiguous TOML section, including its env/tool subtables.
$escapedServerNamePattern = [regex]::Escape($ServerName)
$sectionPattern = "(?ms)^\[mcp_servers\.$escapedServerNamePattern\]\r?\n.*?(?=^\[(?!mcp_servers\.$escapedServerNamePattern(?:\.|\]))|\z)"
$withoutOldSection = [regex]::Replace($existing, $sectionPattern, '').TrimEnd()

function ConvertTo-TomlBasicString([string] $Value) {
    return $Value.Replace('\', '\\').Replace('"', '\"')
}

$escapedExe = ConvertTo-TomlBasicString ([System.IO.Path]::GetFullPath($exe))
$section = @"
[mcp_servers.$ServerName]
command = "$escapedExe"
enabled = true
required = true
startup_timeout_sec = 15
tool_timeout_sec = 60
default_tools_approval_mode = "writes"
"@

if ($DisableInput) {
    $section += @"


[mcp_servers.$ServerName.env]
WIN10_DESKTOP_MCP_DISABLE_INPUT = "1"
"@
}

$newConfig = if ([string]::IsNullOrWhiteSpace($withoutOldSection)) {
    $section.Trim() + [Environment]::NewLine
} else {
    $withoutOldSection + [Environment]::NewLine + [Environment]::NewLine + $section.Trim() + [Environment]::NewLine
}

if ($PSCmdlet.ShouldProcess($ConfigPath, 'Register Win10DesktopMcp in Codex config')) {
    if (Test-Path -LiteralPath $ConfigPath) {
        $backup = "$ConfigPath.backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
        Copy-Item -LiteralPath $ConfigPath -Destination $backup
        Write-Host "Backup: $backup"
    }
    [System.IO.File]::WriteAllText(
        [System.IO.Path]::GetFullPath($ConfigPath),
        $newConfig,
        [System.Text.UTF8Encoding]::new($false))
    Write-Host "Registered [mcp_servers.$ServerName] in $ConfigPath"
    Write-Host 'Restart Codex, then use /mcp or Settings > MCP servers to verify the connection.'
}
