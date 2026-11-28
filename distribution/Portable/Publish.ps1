param(
    [string]$RuntimeVersion
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$appProject = Join-Path $repoRoot 'src/Zarek.AutoClicker.Desktop/Zarek.AutoClicker.Desktop.csproj'
$artifacts = Join-Path $repoRoot 'artifacts'
$product = Get-Content -Raw (Join-Path $repoRoot 'config/product.json') | ConvertFrom-Json
$delivery = Join-Path $artifacts "v$($product.version)"

if (-not $RuntimeVersion) {
    $RuntimeVersion = dotnet --list-runtimes | ForEach-Object {
        if ($_ -match '^Microsoft\.WindowsDesktop\.App (10\.0\.\d+) ') { [version]$Matches[1] }
    } | Sort-Object -Descending | Select-Object -First 1 | ForEach-Object { $_.ToString() }
}
if ($RuntimeVersion -notmatch '^10\.0\.\d+$') {
    throw 'Indica una versión estable 10.0.x del entorno de ejecución de escritorio.'
}

$cache = (dotnet nuget locals global-packages --list) -split ': ', 2
if ($LASTEXITCODE -ne 0 -or $cache.Length -ne 2) { throw 'No se pudo localizar la caché de paquetes de .NET.' }
$corePackage = Join-Path $cache[1] "microsoft.netcore.app.runtime.win-x64/$RuntimeVersion"
$desktopPackage = Join-Path $cache[1] "microsoft.windowsdesktop.app.runtime.win-x64/$RuntimeVersion"

$hashes = foreach ($variant in @('autocontenido', 'ligero')) {
    $selfContained = $variant -eq 'autocontenido'
    $portable = Join-Path $delivery "portable-$variant"
    $build = Join-Path $artifacts "build-portable-$variant"
    $publishArgs = @('publish', $appProject, '-c', 'Release', '-r', 'win-x64',
        '--self-contained', $selfContained.ToString().ToLowerInvariant(), '--artifacts-path', $build,
        '-p:PublishTrimmed=false', '-p:PublishSingleFile=false', '-p:DebugType=none', '-p:DebugSymbols=false',
        "-p:PathMap=$repoRoot=/_/", "-p:RuntimeFrameworkVersion=$RuntimeVersion", '-o', $portable)
    dotnet @publishArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish ($variant) finalizó con código $LASTEXITCODE." }

    if ($selfContained) {
        $notices = Join-Path $portable 'legal/runtime'
        New-Item -ItemType Directory -Force -Path $notices | Out-Null
        Copy-Item -LiteralPath (Join-Path $corePackage 'LICENSE.TXT') -Destination (Join-Path $notices 'Microsoft.NETCore.App-LICENSE.txt') -Force
        Copy-Item -LiteralPath (Join-Path $corePackage 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $notices 'Microsoft.NETCore.App-THIRD-PARTY-NOTICES.txt') -Force
        Copy-Item -LiteralPath (Join-Path $desktopPackage 'LICENSE') -Destination (Join-Path $notices 'Microsoft.WindowsDesktop.App-LICENSE.txt') -Force
    }

    $archive = Join-Path $delivery "ZAREK-AutoClicker-Pro-$($product.version)-win-x64-$variant.zip"
    Compress-Archive -Path (Join-Path $portable '*') -DestinationPath $archive -Force
    $file = Get-Item -LiteralPath $archive
    Get-Item -LiteralPath $archive | Select-Object FullName,Length | Out-Host
    '{0} *{1}' -f (Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash.ToLowerInvariant(), $file.Name
}
$hashes | Set-Content -LiteralPath (Join-Path $delivery 'SHA256SUMS.txt') -Encoding ASCII
$hashes
