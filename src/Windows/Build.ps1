# 发布本机 Windows x64 框架依赖单文件。仅使用本机 .NET SDK。
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$OutputDir
)

$ErrorActionPreference = 'Stop'
if ($OutputDir -notmatch '^[a-zA-Z]:[\\/]') {
    throw '请指定本机绝对路径，目标目录必须为空。'
}
$target = [IO.Path]::GetFullPath($OutputDir)
if ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($target)).DriveType -notin @('Fixed', 'Removable')) {
    throw '请选择本机磁盘上的空目录。'
}
for ($parent = [IO.DirectoryInfo]::new($target); $null -ne $parent; $parent = $parent.Parent) {
    if ($parent.Exists -and ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw '目标路径不能经过链接或目录联接。'
    }
}
if (Test-Path -LiteralPath $target) {
    if (-not [IO.Directory]::Exists($target) -or (Get-ChildItem -LiteralPath $target -Force | Select-Object -First 1)) {
        throw '目标路径不是空目录，已保留所有原有文件。'
    }
} else {
    [void][IO.Directory]::CreateDirectory($target)
}
$project = Join-Path $PSScriptRoot 'GameProducerWorkbench.csproj'
$stageName = '.build-' + [Guid]::NewGuid().ToString('N')
$stage = Join-Path $target $stageName
$feed = Join-Path $stage 'offline'
$config = Join-Path $stage 'NuGet.Config'
$artifacts = Join-Path $stage 'artifacts'
$publish = Join-Path $stage 'app'
$settings = @{
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    DOTNET_CLI_HOME = $stage
    DOTNET_NOLOGO = '1'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    NUGET_PACKAGES = (Join-Path $stage 'packages')
    NUGET_HTTP_CACHE_PATH = (Join-Path $stage 'cache')
    NUGET_PLUGINS_CACHE_PATH = (Join-Path $stage 'plugins')
    NUGET_SCRATCH = (Join-Path $stage 'scratch')
    TMP = $stage
    TEMP = $stage
}
$original = @{}
[void][IO.Directory]::CreateDirectory($feed)
try {
    # 限定到本机 .NET 10 正式 SDK。仅向空的本地源还原，无需用户的 NuGet 配置或缓存。
    [IO.File]::WriteAllText((Join-Path $stage 'global.json'),
        '{"sdk":{"version":"10.0.100","rollForward":"latestFeature","allowPrerelease":false}}')
    [IO.File]::WriteAllText($config, '<configuration><packageSources><clear /></packageSources></configuration>')
    foreach ($name in $settings.Keys) {
        $original[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $settings[$name])
    }
    $arguments = @(
        'publish', $project, '--configuration', 'Release', '--runtime', 'win-x64',
        '--self-contained', 'false', '--source', $feed, '--artifacts-path', $artifacts,
        '--output', $publish, '--disable-build-servers', '-p:PublishSingleFile=true',
        "-p:RestoreConfigFile=$config", '-p:UseSharedCompilation=false',
        '-p:EnableRuntimePackDownload=false', '-p:PublishSelfContained=false',
        '-p:DebugType=none', '-p:DebugSymbols=false'
    )
    Push-Location -LiteralPath $stage
    try {
        & dotnet.exe @arguments
        if ($LASTEXITCODE -ne 0) {
            throw '打包未完成。请确认已安装 Windows x64 的 .NET 10 SDK，且所有页面源码齐全。'
        }
    }
    finally {
        Pop-Location
    }
    $files = @(Get-ChildItem -LiteralPath $publish -Force)
    if ($files.Count -ne 1 -or $files[0].Name -ne 'GameProducerWorkbench.exe' -or $files[0].Length -le 0) {
        throw '未能生成独立的 GameProducerWorkbench.exe。'
    }
    $output = Join-Path $target 'GameProducerWorkbench.exe'
    [IO.File]::Copy($files[0].FullName, $output, $false)
    Get-FileHash -LiteralPath $output -Algorithm SHA256
}
finally {
    foreach ($name in $original.Keys) {
        [Environment]::SetEnvironmentVariable($name, $original[$name])
    }
    # 只清理本次在空目录下创建的、经核实的临时目录。
    $actual = Get-Item -LiteralPath $stage -Force
    if ($actual.Name -eq $stageName -and $actual.FullName -eq [IO.Path]::GetFullPath($stage) -and
        $actual.Parent.FullName -eq [IO.DirectoryInfo]::new($target).FullName.TrimEnd('\') -and
        -not ($actual.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $actual.FullName -Recurse -Force
    }
}
