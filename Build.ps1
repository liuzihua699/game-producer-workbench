[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '.artifacts'),
    [string]$StoreDirectory = '',
    [switch]$SkipInstall,
    [switch]$DesktopOnly
)
$ErrorActionPreference = 'Stop'
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$source = Join-Path $PSScriptRoot 'src\Desktop\TeamProgress.csproj'
$pkg = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'web\package.json') -Raw | ConvertFrom-Json
$version = $pkg.version
if ($version -ne (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'VERSION') -Raw).Trim() -or
    $version -ne ([xml](Get-Content -LiteralPath $source -Raw)).Project.PropertyGroup.Version) {
    throw 'VERSION, web/package.json and the desktop version must agree.'
}
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid package version.' }
$target = Join-Path $OutputDirectory ('TeamProgress-' + $version + '-win-x64')
if ((Test-Path -LiteralPath $target) -or (Test-Path -LiteralPath ($target + '.zip'))) {
    $target += '-' + [DateTime]::Now.ToString('yyyyMMdd-HHmmss-fff')
}
$bundle = $target + '.zip'
if ((Test-Path -LiteralPath $target) -or (Test-Path -LiteralPath $bundle)) {
    throw 'Please choose an unused build directory.'
}
Push-Location -LiteralPath (Join-Path $PSScriptRoot 'web')
try {
    if (-not $SkipInstall) {
        $flags = @('install','--frozen-lockfile','--ignore-scripts')
        if ($StoreDirectory) { $flags += '--store-dir=' + $StoreDirectory }
        & pnpm @flags
        if ($LASTEXITCODE -ne 0) { throw 'Frontend restore failed.' }
    }
    & pnpm run build
    if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' }
    & node (Join-Path $PSScriptRoot 'tests\model.mjs')
    if ($LASTEXITCODE -ne 0) { throw 'Data model test failed.' }
    & node (Join-Path $PSScriptRoot 'tests\graph.mjs')
    if ($LASTEXITCODE -ne 0) { throw 'Graph model test failed.' }
} finally {
    Pop-Location
}
& dotnet restore $source --locked-mode
if ($LASTEXITCODE -ne 0) { throw 'Desktop restore failed.' }
& dotnet publish $source --no-restore -c Release -o $target
if ($LASTEXITCODE -ne 0) { throw 'Desktop publish failed.' }
foreach ($name in @('TeamProgress.exe','TeamProgress.dll','TeamProgress.Core.dll','WebView2Loader.dll',
                    'licenses\shadcn-admin.txt','licenses\third-party.md','licenses\webview2.txt','licenses\lucide.txt',
                    'licenses\meshoptimizer.txt','licenses\fflate.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $target $name) -PathType Leaf)) { throw "Missing file $name" }
}
$files = Get-ChildItem -LiteralPath $target -File -Recurse
$invalid = $files | Where-Object { $_.Extension -notin '.json','.txt','.dll','.md','.exe' -or
    ($_.Extension -eq '.json' -and $_.Name -notin 'TeamProgress.runtimeconfig.json','TeamProgress.deps.json') }
if ($invalid) { throw "Unexpected package files $($invalid.Name -join ', ')" }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Usage.md') -Destination $target
Compress-Archive -LiteralPath $target -DestinationPath $bundle -CompressionLevel Optimal
Get-FileHash -LiteralPath $bundle -Algorithm SHA256
if (-not $DesktopOnly) {
    $destination = $target + '-installer'
    $builder = Join-Path $PSScriptRoot 'tools\package.py'
    $arguments = @('-I', '-B', '-S', '-X', 'utf8', $builder,
                   '--exe', (Join-Path $target 'TeamProgress.exe'), '--output', $destination)
    if (Get-Command py.exe -ErrorAction SilentlyContinue) { & py.exe -3.12 @arguments }
    else { & python.exe @arguments }
    if ($LASTEXITCODE -ne 0) { throw 'Workbench package failed.' }
    Write-Host "Installer package: $destination"
}
