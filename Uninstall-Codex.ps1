[CmdletBinding(SupportsShouldProcess)]
param(
    [string] $ConfigPath = (Join-Path $env:USERPROFILE '.codex\config.toml'),
    [ValidatePattern('^[A-Za-z0-9_-]+$')]
    [string] $ServerName = 'computer_use_fix'
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $ConfigPath)) {
    Write-Host "Config does not exist: $ConfigPath"
    return
}

$existing = Get-Content -LiteralPath $ConfigPath -Raw
$escapedServerNamePattern = [regex]::Escape($ServerName)
$sectionPattern = "(?ms)^\[mcp_servers\.$escapedServerNamePattern\]\r?\n.*?(?=^\[(?!mcp_servers\.$escapedServerNamePattern(?:\.|\]))|\z)"
$updated = [regex]::Replace($existing, $sectionPattern, '').TrimEnd() + [Environment]::NewLine

if ($updated -eq $existing) {
    Write-Host "[mcp_servers.$ServerName] is not registered in this config."
    return
}

if ($PSCmdlet.ShouldProcess($ConfigPath, 'Remove Win10DesktopMcp from Codex config')) {
    $backup = "$ConfigPath.backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
    Copy-Item -LiteralPath $ConfigPath -Destination $backup
    [System.IO.File]::WriteAllText(
        [System.IO.Path]::GetFullPath($ConfigPath),
        $updated,
        [System.Text.UTF8Encoding]::new($false))
    Write-Host "Removed [mcp_servers.$ServerName]. Backup: $backup"
}
