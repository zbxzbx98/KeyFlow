[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location -LiteralPath $root

function Invoke-Checked {
    param([string]$Label, [scriptblock]$Action)
    Write-Host "== $Label ==" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "$Label failed with exit code $LASTEXITCODE" }
}

$props = [xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Encoding UTF8 -Raw)
$version = [string]$props.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($version)) { $version = '0.2.0' }

Invoke-Checked 'Build KeyFlow app (Release)' { dotnet build .\src\KeyFlow.App\KeyFlow.App.csproj -c Release --nologo }
Invoke-Checked 'Build input probe (Release)' { dotnet build .\src\KeyFlow.InputProbe\KeyFlow.InputProbe.csproj -c Release --nologo }
Invoke-Checked 'Build core tests (Release)' { dotnet build .\tests\KeyFlow.Tests\KeyFlow.Tests.csproj -c Release --nologo }

if (-not $SkipTests) {
    Invoke-Checked 'Run core safety tests (mock backend, no real input)' {
        dotnet run --project .\tests\KeyFlow.Tests\KeyFlow.Tests.csproj -c Release --no-build --nologo
    }
}

if (-not $SkipPublish) {
    $distRoot = Join-Path $root 'dist'
    $dist = Join-Path $distRoot 'KeyFlow'
    $distFull = [IO.Path]::GetFullPath($dist)
    $expected = [IO.Path]::GetFullPath((Join-Path $root 'dist\KeyFlow'))
    $workspaceFull = [IO.Path]::GetFullPath($root).TrimEnd('\') + '\'
    if ($distFull -ne $expected -or -not $distFull.StartsWith($workspaceFull, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to publish outside workspace dist directory: $distFull"
    }

    # The working dist folder may contain the user's own scripts/settings/logs.
    # Preserve them across a rebuild, but never put runtime data into the release zip.
    $runtimeData = Join-Path $distFull 'data'
    $backup = [IO.Path]::GetFullPath((Join-Path $root 'artifacts\dist-data-preserve'))
    $artifactsFull = [IO.Path]::GetFullPath((Join-Path $root 'artifacts')).TrimEnd('\') + '\'
    if (-not $backup.StartsWith($artifactsFull, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Unexpected data backup path: $backup"
    }
    $hadRuntimeData = $false
    if (Test-Path -LiteralPath $runtimeData) {
        if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Recurse -Force }
        New-Item -ItemType Directory -Force -Path (Split-Path $backup) | Out-Null
        Copy-Item -LiteralPath $runtimeData -Destination $backup -Recurse -Force
        $hadRuntimeData = $true
        Write-Host 'Preserving existing dist runtime data (data/ will be restored after the clean publish).' -ForegroundColor Yellow
    }
    elseif (Test-Path -LiteralPath $backup) {
        # A previous interrupted publish left a preserved copy behind.
        $hadRuntimeData = $true
        Write-Host 'Found preserved runtime data from an earlier publish; it will be restored.' -ForegroundColor Yellow
    }

    $zip = Join-Path $distRoot ("KeyFlow-v{0}-win-x64.zip" -f $version)
    try {
        if (Test-Path -LiteralPath $distFull) { Remove-Item -LiteralPath $distFull -Recurse -Force }
        Invoke-Checked 'Publish self-contained single-file win-x64 app' {
            dotnet publish .\src\KeyFlow.App\KeyFlow.App.csproj -c Release -r win-x64 --self-contained true `
                -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
                -p:IncludeNativeLibrariesForSelfExtract=true -o $distFull --nologo
        }

        # Release packages carry only the program, driver files, licenses and one plain-text guide.
        Copy-Item -LiteralPath (Join-Path $root 'docs\使用说明.txt') -Destination (Join-Path $distFull '使用说明.txt') -Force
        Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $distFull 'LICENSE.txt') -Force
        Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination (Join-Path $distFull 'THIRD-PARTY-NOTICES.txt') -Force

        if (Test-Path -LiteralPath $distRoot) {
            Get-ChildItem -LiteralPath $distRoot -Filter 'KeyFlow-v*-win-x64.zip' -File | ForEach-Object {
                Remove-Item -LiteralPath $_.FullName -Force
            }
        }
        Write-Host '== Create portable zip (clean distribution, no runtime data) ==' -ForegroundColor Cyan
        Compress-Archive -LiteralPath $distFull -DestinationPath $zip -CompressionLevel Optimal -Force

        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [IO.Compression.ZipFile]::OpenRead($zip)
        try {
            $forbidden = @($archive.Entries | Where-Object {
                $_.FullName -match '(^|\\)(data|docs|tests|artifacts)(\\|$)' -or
                $_.FullName -match '\.(png|jpg|jpeg|gif|ico|log)$'
            })
            if ($forbidden.Count -gt 0) {
                throw ('Release archive contains files that must not be shipped: ' + (($forbidden | ForEach-Object { $_.FullName }) -join ', '))
            }
        }
        finally {
            $archive.Dispose()
        }
    }
    finally {
        if ($hadRuntimeData -and (Test-Path -LiteralPath $backup)) {
            if (Test-Path -LiteralPath $runtimeData) { Remove-Item -LiteralPath $runtimeData -Recurse -Force }
            New-Item -ItemType Directory -Force -Path $distFull | Out-Null
            Copy-Item -LiteralPath $backup -Destination $runtimeData -Recurse -Force
            Remove-Item -LiteralPath $backup -Recurse -Force
            Write-Host 'Restored existing dist runtime data (kept out of the release zip).' -ForegroundColor Yellow
        }
    }

    Write-Host ("Published: {0} ({1:N1} MB incl. restored runtime data, if any)" -f $distFull, ((Get-ChildItem -LiteralPath $distFull -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)) -ForegroundColor Green
    Write-Host ("Archive:   {0} ({1:N1} MB, clean release)" -f $zip, ((Get-Item -LiteralPath $zip).Length / 1MB)) -ForegroundColor Green
}

Write-Host 'Build script finished.' -ForegroundColor Green
