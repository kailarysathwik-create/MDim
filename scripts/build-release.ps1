param(
    [string]$Version = "1.0.0",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

try {
    Write-Host "=== MDim v$Version Release Build ===" -ForegroundColor Cyan

    if (-not $SkipTests) {
        Write-Host "[1/4] Running unit tests..." -ForegroundColor Yellow
        dotnet test "tests/MDim.Core.Tests/MDim.Core.Tests.csproj" -c Release
        if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE)" }
    }

    Write-Host "[2/4] Publishing self-contained single-file win-x64 exe..." -ForegroundColor Yellow
    dotnet publish "src/MDim.App/MDim.App.csproj" -c Release -r win-x64 `
        --self-contained true `
        -p:Version=$Version `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -o "publish/win-x64"
    if ($LASTEXITCODE -ne 0) { throw "Publish failed ($LASTEXITCODE)" }

    $distDir = Join-Path $root "dist"
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null

    Write-Host "[3/4] Creating portable zip archive..." -ForegroundColor Yellow
    $stage = Join-Path $distDir "stage-$Version"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Copy-Item "publish/win-x64/MDim.exe", "README.md", "LICENSE", "THIRD_PARTY_NOTICES.md" -Destination $stage
    $zipPath = Join-Path $distDir "MDim-$Version-win-x64-portable.zip"
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Compress-Archive -Path "$stage\*" -DestinationPath $zipPath -CompressionLevel Optimal
    Remove-Item $stage -Recurse -Force

    Write-Host "[4/4] Building installer (if Inno Setup 6 is installed)..." -ForegroundColor Yellow
    $iscc = Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
    if (-not $iscc) {
        foreach ($cand in @(
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles}\Inno Setup 6\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
        )) {
            if (Test-Path $cand) { $iscc = $cand; break }
        }
    }

    if ($iscc) {
        & $iscc "/DAppVersion=$Version" "installer\MDim.iss"
        if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)" }
    } else {
        Write-Warning "Inno Setup 6 (ISCC.exe) not found. Portable zip is ready; install JRSoftware.InnoSetup to build MDim-Setup-$Version-win-x64.exe."
    }

    $sumsFile = Join-Path $distDir "SHA256SUMS.txt"
    $artifacts = Get-ChildItem $distDir -File | Where-Object { $_.Extension -in ".exe", ".zip" }
    $artifacts | ForEach-Object {
        $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $($_.Name)"
    } | Set-Content -Path $sumsFile -Encoding ascii

    Write-Host "`n=== Release Artifacts ===" -ForegroundColor Green
    Get-ChildItem $distDir -File | Select-Object Name, @{Name="SizeMB";Expression={[math]::Round($_.Length/1MB,2)}} | Format-Table -AutoSize
}
finally {
    Pop-Location
}
