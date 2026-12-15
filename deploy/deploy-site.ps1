# 玄风桌面版 · 官网部署脚本
#
# 用法：
#   .\deploy\deploy-site.ps1
#   .\deploy\deploy-site.ps1 -Host 45.114.126.48 -Port 2222 -User root
#
# 依赖：Windows 自带的 OpenSSH 客户端（ssh.exe / scp.exe）。
# 认证：优先 SSH 密钥；没有密钥时用 SSH_ASKPASS 喂密码（无需手输）。
#
# 做的事：
#   1. 校正本地 docs/ 完整性
#   2. 远端建目录、上传
#   3. 修复权限（nginx worker 需可读）
#   4. 安装并启用 nginx 站点配置
#   5. 自检：curl 首页与静态资源

[CmdletBinding()]
param(
    [string]$ServerHost = '45.114.126.48',
    [int]$Port = 2222,
    [string]$User = 'root',
    [string]$RemoteDir = '/var/www/xuanfeng',
    [string]$SiteName = 'xuanfeng',
    [switch]$SkipInstallNginx,
    [switch]$SkipVerify
)

$ErrorActionPreference = 'Continue'   # 远端 stderr 常被 PowerShell 视为 NativeCommandError，不能让它中断部署
$repoRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$docsDir = Join-Path $repoRoot 'docs'
$script:hadError = $false

function Write-Step($m) { Write-Host "==> $m" -ForegroundColor Cyan }
function Write-Ok($m)   { Write-Host "    $m" -ForegroundColor DarkGray }
function Write-Bad($m)  { Write-Host "    $m" -ForegroundColor Red }

# ---------------------------------------------------------------- 0. 认证
# 密码从环境变量读，避免写进脚本；未提供则依赖密钥认证
$pass = $env:XF_DEPLOY_PASS
if ($pass) {
    $askpass = Join-Path $env:TEMP 'xf_askpass.cmd'
    "@echo off`r`necho $pass" | Set-Content $askpass -Encoding ASCII
    $env:SSH_ASKPASS = $askpass
    $env:SSH_ASKPASS_REQUIRE = 'force'
    $env:DISPLAY = 'localhost:0'
    Write-Ok "使用 SSH_ASKPASS 密码认证"
} else {
    Write-Ok "使用 SSH 密钥认证"
}

$sshOpts = @(
    '-p', "$Port",
    '-o', 'StrictHostKeyChecking=no',
    '-o', 'UserKnownHostsFile=/dev/null',
    '-o', 'NumberOfPasswordPrompts=1',
    '-o', 'LogLevel=ERROR',
    '-o', 'ConnectTimeout=15'
)
if ($pass) {
    $sshOpts += @('-o', 'PreferredAuthentications=password', '-o', 'PubkeyAuthentication=no')
}
$target = "$User@$ServerHost"

function Invoke-Remote([string]$cmd) {
    # 注意：命令经 PowerShell → cmd 行 → bash 传递，引号容易被吞。
    # 复杂脚本请用 Invoke-RemoteScript 走 stdin，避免多层转义。
    $out = & ssh @sshOpts $target $cmd 2>&1
    $code = $LASTEXITCODE
    if ($out) { $out | ForEach-Object { Write-Ok $_ } }
    return $code
}

function Invoke-RemoteScript([string]$script) {
    # 把脚本以纯 LF 写入临时文件，再用管道送入远端 bash -s，彻底绕开引号与 CRLF 问题。
    # 关键：写文件时必须是 byte 级 LF（不能靠 Get-Content -Raw 回读，那会带回 \r）。
    $tmp = Join-Path $env:TEMP ("xf_remote_" + [guid]::NewGuid().ToString("N") + ".sh")
    $normalized = $script -replace "`r`n", "`n" -replace "`r", "`n"
    [IO.File]::WriteAllText($tmp, $normalized, (New-Object System.Text.UTF8Encoding $false))
    try {
        # 用 cmd /c 重定向供 stdin，避免 PowerShell 管道插入 CR
        $out = & cmd /c "ssh $($sshOpts -join ' ') $target `"bash -s`" < `"$tmp`"" 2>&1
        $code = $LASTEXITCODE
        if ($out) { $out | ForEach-Object { Write-Ok $_ } }
        if ($code -ne 0) { $script:hadError = $true }
        return $code
    } finally {
        Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    }
}

# ---------------------------------------------------------------- 1. 本地校验
Write-Step "校验本地站点文件"
$required = @('index.html', 'assets\style.css', 'assets\site.js')
foreach ($f in $required) {
    $p = Join-Path $docsDir $f
    if (-not (Test-Path $p)) { throw "缺少文件：$p" }
    $fi = Get-Item $p
    Write-Ok ("{0,-22} {1,7:N1} KB" -f $f, ($fi.Length / 1KB))
}

# ---------------------------------------------------------------- 2. 连通性
Write-Step "检查 SSH 连通性（$ServerHost`:$Port）"
$tcp = Test-NetConnection -ComputerName $ServerHost -Port $Port -WarningAction SilentlyContinue -ErrorAction SilentlyContinue
if (-not $tcp.TcpTestSucceeded) { throw "无法连接 $ServerHost`:$Port" }
Write-Ok "端口可达"

# ---------------------------------------------------------------- 3. 系统信息
Write-Step "远端环境"
Invoke-RemoteScript @'
. /etc/os-release
echo "$PRETTY_NAME"
echo "CPU: $(nproc) cores"
free -m | awk 'NR==2{printf "Mem: %sMB total, %sMB available\n",$2,$7}'
python3 --version 2>/dev/null || true
'@ | Out-Null

# ---------------------------------------------------------------- 4. nginx
if (-not $SkipInstallNginx) {
    Write-Step "安装 nginx（已装则跳过）"
    # 注意：脚本经管道送入 bash -s，无法再做 2>&1 重定向，写法要避免它
    Invoke-RemoteScript @'
if ! command -v nginx >/dev/null 2>&1; then
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -qq >/dev/null
  apt-get install -y -qq nginx >/dev/null
fi
dpkg-query -W -f='nginx ${Version}\n' nginx 2>/dev/null || echo "nginx installed"
'@ | Out-Null
}

# ---------------------------------------------------------------- 5. 上传
Write-Step "上传站点文件 → $RemoteDir"
Invoke-Remote "mkdir -p $RemoteDir && rm -rf $RemoteDir/*" | Out-Null

$scpOpts = @(
    '-P', "$Port",
    '-o', 'StrictHostKeyChecking=no',
    '-o', 'UserKnownHostsFile=/dev/null',
    '-o', 'LogLevel=ERROR',
    '-r'
)
if ($pass) {
    $scpOpts += @('-o', 'PreferredAuthentications=password', '-o', 'PubkeyAuthentication=no')
}

& scp @scpOpts (Join-Path $docsDir 'index.html') "${target}:$RemoteDir/" 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "index.html 上传失败" }
& scp @scpOpts (Join-Path $docsDir 'assets') "${target}:$RemoteDir/" 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "assets 上传失败" }

# 修复权限：scp -r 建出的目录是 700，nginx worker 读不到
Write-Step "修复权限"
Invoke-RemoteScript @"
set -e
chown -R root:root $RemoteDir
find $RemoteDir -type d -exec chmod 755 {} \;
find $RemoteDir -type f -exec chmod 644 {} \;
echo '--- 文件清单 ---'
find $RemoteDir -type f -printf '%M %s %p\n' | sort
"@ | Out-Null

# ---------------------------------------------------------------- 6. 站点配置
Write-Step "写入 nginx 站点配置"
$confPath = Join-Path $repoRoot 'deploy\nginx-xuanfeng.conf'
if (-not (Test-Path $confPath)) { throw "缺少 $confPath" }

$tmpConf = Join-Path $env:TEMP "$SiteName.conf"
# nginx 不认 UTF-8 BOM（会报 unknown directive "?server"），必须无 BOM + LF
$confText = (Get-Content $confPath -Raw -Encoding UTF8) -replace "`r`n", "`n"
[IO.File]::WriteAllText($tmpConf, $confText, (New-Object System.Text.UTF8Encoding $false))
& scp @scpOpts $tmpConf "${target}:/etc/nginx/sites-available/$SiteName.conf" 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "配置上传失败" }

Invoke-RemoteScript @"
set -e
ln -sf /etc/nginx/sites-available/$SiteName.conf /etc/nginx/sites-enabled/$SiteName.conf
rm -f /etc/nginx/sites-enabled/default
nginx -t
systemctl enable nginx >/dev/null 2>&1 || true
systemctl restart nginx
sleep 1
echo -n 'nginx: '; systemctl is-active nginx
"@ | Out-Null

# ---------------------------------------------------------------- 7. 自检
if (-not $SkipVerify) {
    Write-Step "服务端自检"
    Invoke-RemoteScript @'
for p in / /assets/style.css /assets/site.js /assets/app.ico /healthz; do
  printf '%-22s ' "$p"
  curl -s -o /dev/null -w 'HTTP %{http_code}  %{size_download} bytes\n' "http://127.0.0.1$p"
done
echo -n 'title: '; curl -s http://127.0.0.1/ | grep -o '<title>[^<]*</title>' | head -1
'@ | Out-Null

    Write-Step "公网自检"
    foreach ($path in @('/', '/assets/style.css', '/healthz')) {
        $url = "http://$ServerHost$path"
        try {
            $r = Invoke-WebRequest -Uri $url -TimeoutSec 12 -UseBasicParsing
            Write-Ok ("{0,-22} HTTP {1}  {2} bytes" -f $path, $r.StatusCode, $r.RawContentLength)
        } catch {
            Write-Bad ("{0,-22} 失败：{1}" -f $path, $_.Exception.Message)
        }
    }

    # 端口是否对外开放
    Write-Step "公网端口"
    $t80 = Test-NetConnection -ComputerName $ServerHost -Port 80 -WarningAction SilentlyContinue -ErrorAction SilentlyContinue
    if ($t80.TcpTestSucceeded) { Write-Ok "80 端口开放" } else { Write-Bad "80 端口不通（可能被防火墙/安全组拦截）" }
}

Write-Step "部署完成"
Write-Host "    站点地址： http://$ServerHost/" -ForegroundColor Green
