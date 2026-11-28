param(
    [string]$RuntimeVersion
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$appProject = Join-Path $repoRoot 'src/Zarek.AutoClicker.Desktop/Zarek.AutoClicker.Desktop.csproj'
$artifacts = Join-Path $repoRoot 'artifacts'
$portable = Join-Path $artifacts 'portable'
$build = Join-Path $artifacts 'build'
$product = Get-Content -Raw (Join-Path $repoRoot 'config/product.json') | ConvertFrom-Json

if (-not $RuntimeVersion) {
    $RuntimeVersion = dotnet --list-runtimes | ForEach-Object {
        if ($_ -match '^Microsoft\.WindowsDesktop\.App (10\.0\.\d+) ') { [version]$Matches[1] }
    } | Sort-Object -Descending | Select-Object -First 1 | ForEach-Object { $_.ToString() }
}
if ($RuntimeVersion -notmatch '^10\.0\.\d+$') {
    throw 'Indica una versión estable 10.0.x del entorno de ejecución de escritorio.'
}

$publishArgs = @('publish', $appProject, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
    '--artifacts-path', $build, '-p:PublishTrimmed=false', '-p:PublishSingleFile=false',
    '-p:DebugType=none', '-p:DebugSymbols=false', "-p:PathMap=$repoRoot=/_/",
    "-p:RuntimeFrameworkVersion=$RuntimeVersion", '-o', $portable)
dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish finalizó con código $LASTEXITCODE." }
Get-ChildItem -LiteralPath $portable -File -Filter 'Zarek.AutoClicker.*.pdb' | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName
}

$cache = (dotnet nuget locals global-packages --list) -split ': ', 2
if ($LASTEXITCODE -ne 0 -or $cache.Length -ne 2) { throw 'No se pudo localizar la caché de paquetes de .NET.' }
$corePackage = Join-Path $cache[1] "microsoft.netcore.app.runtime.win-x64/$RuntimeVersion"
$desktopPackage = Join-Path $cache[1] "microsoft.windowsdesktop.app.runtime.win-x64/$RuntimeVersion"
$notices = Join-Path $portable 'legal/runtime'
New-Item -ItemType Directory -Force -Path $notices | Out-Null
Copy-Item -LiteralPath (Join-Path $corePackage 'LICENSE.TXT') -Destination (Join-Path $notices 'Microsoft.NETCore.App-LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $corePackage 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $notices 'Microsoft.NETCore.App-THIRD-PARTY-NOTICES.txt') -Force
Copy-Item -LiteralPath (Join-Path $desktopPackage 'LICENSE') -Destination (Join-Path $notices 'Microsoft.WindowsDesktop.App-LICENSE.txt') -Force

$archive = Join-Path $artifacts "ZAREK-AutoClicker-Pro-$($product.version)-win-x64.zip"
Compress-Archive -Path (Join-Path $portable '*') -DestinationPath $archive -Force
Get-Item -LiteralPath $archive | Select-Object FullName,Length
