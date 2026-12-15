#Requires -Version 5.1
<#
.SYNOPSIS
    构建 XuanFengDesk.exe（无需 .NET SDK / NuGet / 网络）。

.DESCRIPTION
    只用系统自带的 C# 编译器（csc.exe）把 src\*.cs 编译成单个 exe。
    编译器与引用程序集均通过动态探测获得，因此本脚本在以下环境都可用：
      - 开发机（.NET Framework 4.x 自带 csc）
      - GitHub Actions windows-latest（Framework64 下的 csc 或 VS 的 Roslyn）
      - 任意只装了 .NET Framework 运行时的 Windows

.PARAMETER Run
    编译成功后立即启动。

.PARAMETER Configuration
    Debug 或 Release（默认 Release）。Debug 保留调试符号。

.PARAMETER OutDir
    输出目录，默认为 <repo>\build。

.EXAMPLE
    .\build.ps1
    .\build.ps1 -Run
    .\build.ps1 -Configuration Debug
#>
[CmdletBinding()]
param(
    [switch]$Run,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $OutDir) { $OutDir = Join-Path $repoRoot 'build' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function Write-Step($msg) { Write-Host "==> $msg" -ForegroundColor Cyan }
function Write-Ok($msg) { Write-Host "    $msg" -ForegroundColor DarkGray }

# ---------------------------------------------------------------------------
# 1. 定位 csc.exe
# ---------------------------------------------------------------------------
function Resolve-Csc {
    $frameworkDirs = @(
        "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319",
        "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
    )
    foreach ($d in $frameworkDirs) {
        $p = Join-Path $d 'csc.exe'
        if (Test-Path $p) { return $p }
    }

    # 回退：Visual Studio 自带的 Roslyn csc
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $vsPath = & $vswhere -latest -products * -property installationPath 2>$null
        if ($vsPath) {
            $roslyn = Get-ChildItem (Join-Path $vsPath 'MSBuild') -Recurse -Filter 'csc.exe' -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match 'Roslyn' } | Select-Object -First 1
            if ($roslyn) { return $roslyn.FullName }
        }
    }

    throw "未找到 csc.exe。请确认已安装 .NET Framework 4.x 或 Visual Studio。"
}

# ---------------------------------------------------------------------------
# 2. 定位 WPF 引用程序集
#    版本号（v4.0_4.0.0.0__<token>）在不同系统上可能不同，因此用通配搜索。
# ---------------------------------------------------------------------------
function Resolve-Reference([string]$assemblyName, [string]$gacHint) {
    $roots = @(
        "$env:WINDIR\Microsoft.NET\assembly\$gacHint",
        "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL",
        "$env:WINDIR\Microsoft.NET\assembly\GAC_32"
    )
    foreach ($root in $roots) {
        if (-not (Test-Path $root)) { continue }
        $dir = Get-ChildItem $root -Directory -Filter $assemblyName -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $dir) { continue }
        $dll = Get-ChildItem $dir.FullName -Recurse -Filter "$assemblyName.dll" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($dll) { return $dll.FullName }
    }

    # 回退：Reference Assemblies（装了 VS / Windows SDK 时存在）
    $refRoot = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework"
    if (Test-Path $refRoot) {
        $ver = Get-ChildItem $refRoot -Directory | Where-Object { $_.Name -match '^v4' } |
            Sort-Object Name -Descending | Select-Object -First 1
        if ($ver) {
            $p = Join-Path $ver.FullName "$assemblyName.dll"
            if (Test-Path $p) { return $p }
        }
    }

    throw "未找到引用程序集 $assemblyName.dll。"
}

Write-Step "检测编译环境"
$csc = Resolve-Csc
Write-Ok "csc     : $csc"

# System / System.Core / System.Xml 由 csc 默认引用，重复引用会触发 CS1703
$references = @(
    @{ Name = 'PresentationFramework'; Gac = 'GAC_MSIL' },
    @{ Name = 'PresentationCore';      Gac = 'GAC_32'   },   # WPF 核心在 GAC_32
    @{ Name = 'WindowsBase';           Gac = 'GAC_MSIL' },
    @{ Name = 'System.Xaml';           Gac = 'GAC_MSIL' },
    @{ Name = 'System.IO.Compression'; Gac = 'GAC_MSIL' },   # ZipArchive / ZipFile（备份功能）
    @{ Name = 'System.IO.Compression.FileSystem'; Gac = 'GAC_MSIL' }
)

$refPaths = @()
foreach ($r in $references) {
    $path = Resolve-Reference $r.Name $r.Gac
    Write-Ok ("{0,-22}: {1}" -f $r.Name, $path)
    $refPaths += $path
}

# ---------------------------------------------------------------------------
# 3. 收集源文件
# ---------------------------------------------------------------------------
$srcDir = Join-Path $repoRoot 'src'
$sources = Get-ChildItem $srcDir -Filter *.cs -File | Sort-Object Name
if ($sources.Count -eq 0) { throw "src\ 下没有 .cs 源文件。" }
Write-Step ("编译 {0} 个源文件（{1}）" -f $sources.Count, $Configuration)

$exePath = Join-Path $OutDir 'XuanFengDesk.exe'
if (Test-Path $exePath) { Remove-Item $exePath -Force }

$cscArgs = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/langversion:5'
    '/utf8output'
    "/out:$exePath"
)
if ($Configuration -eq 'Release') { $cscArgs += '/optimize+' } else { $cscArgs += '/debug+'; $cscArgs += '/define:DEBUG' }

$icon = Join-Path $repoRoot 'assets\app.ico'
if (Test-Path $icon) { $cscArgs += "/win32icon:$icon" }

foreach ($p in $refPaths) { $cscArgs += "/r:$p" }
foreach ($s in $sources) { $cscArgs += $s.FullName }

# ---------------------------------------------------------------------------
# 4. 编译
# ---------------------------------------------------------------------------
$sw = [Diagnostics.Stopwatch]::StartNew()
$output = & $csc $cscArgs 2>&1
$exitCode = $LASTEXITCODE
$sw.Stop()

if ($output) {
    $output | ForEach-Object { $_.ToString() } | Where-Object { $_ -match '\S' } | ForEach-Object { Write-Host $_ }
}

if ($exitCode -ne 0) {
    Write-Host ("编译失败（exit={0}，耗时 {1:N1}s）" -f $exitCode, $sw.Elapsed.TotalSeconds) -ForegroundColor Red
    exit $exitCode
}

$fi = Get-Item $exePath
Write-Step ("编译成功，耗时 {0:N1}s" -f $sw.Elapsed.TotalSeconds)
Write-Host ("    输出 : {0}" -f $fi.FullName) -ForegroundColor Green
Write-Host ("    大小 : {0:N0} KB" -f ($fi.Length / 1KB)) -ForegroundColor Green

# 供 CI 读取
if ($env:GITHUB_OUTPUT) {
    "exe=$exePath" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
    "size=$($fi.Length)" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
}

if ($Run) { Start-Process $fi.FullName }
exit 0
