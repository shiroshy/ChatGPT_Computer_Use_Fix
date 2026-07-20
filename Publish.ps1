[CmdletBinding()]
param(
    [switch] $SkipSelfTest
)

$ErrorActionPreference = 'Stop'
$projectRoot = [System.IO.Path]::GetFullPath($PSScriptRoot)
$project = Join-Path $projectRoot 'Win10DesktopMcp.csproj'
$output = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'dist\win-x64'))

if (-not $output.StartsWith($projectRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to clean publish directory outside the project: $output"
}

if (Test-Path -LiteralPath $output) {
    Remove-Item -LiteralPath $output -Recurse -Force
}

dotnet publish $project `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    --output $output `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:PublishTrimmed=false `
    -p:DebugType=None `
    -p:DebugSymbols=false

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$exe = Join-Path $output 'Win10DesktopMcp.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "Published executable was not created: $exe"
}

if (-not $SkipSelfTest) {
    & $exe --self-test
    if ($LASTEXITCODE -ne 0) {
        throw "Published executable self-test failed with exit code $LASTEXITCODE"
    }

    Write-Host "Published and self-tested: $exe"
} else {
    Write-Host "Published (self-test skipped): $exe"
}
