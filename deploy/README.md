# 部署说明

官网部署到 `45.114.126.48`（Ubuntu 24.04 + nginx 1.24），站点根目录 `/var/www/xuanfeng`。

## 线上地址

```
http://45.114.126.48/
```

## 一键部署

```powershell
$env:XF_DEPLOY_PASS = '你的密码'      # 或先配好 SSH 密钥，然后不设这个变量
.\deploy\deploy-site.ps1
```

脚本做的事：

1. 校验本地 `docs/` 完整性
2. 检查 SSH 连通性
3. 安装 nginx（已装则跳过）
4. 上传 `docs/` 到 `/var/www/xuanfeng`
5. **修复权限**（`scp -r` 建出的目录是 700，nginx worker 读不到）
6. 写入并启用站点配置，`nginx -t` 校验后重启
7. 自检：服务端 curl + 公网 HTTP + 端口探测

可选参数：

| 参数 | 说明 |
| --- | --- |
| `-ServerHost` | 服务器地址，默认 `45.114.126.48` |
| `-Port` | SSH 端口，默认 `2222` |
| `-User` | 登录用户，默认 `root` |
| `-RemoteDir` | 站点目录，默认 `/var/www/xuanfeng` |
| `-SkipInstallNginx` | 跳过 nginx 安装检查 |
| `-SkipVerify` | 跳过自检 |

## 只更新内容

改完 `docs/` 后重跑脚本即可。它会先清空远端目录再上传，避免残留旧文件：

```powershell
$env:XF_DEPLOY_PASS = '...'
.\deploy\deploy-site.ps1 -SkipInstallNginx
```

## 建议改用密钥登录

密码写在环境变量里不够稳妥，建议一次性配好密钥：

```bash
# 本地生成（若还没有）
ssh-keygen -t ed25519 -f $env:USERPROFILE\.ssh\xf_deploy

# 上传公钥（用密码登录一次）
type $env:USERPROFILE\.ssh\xf_deploy.pub | ssh -p 2222 root@45.114.126.48 "mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys && chmod 600 ~/.ssh/authorized_keys"
```

之后 `deploy-site.ps1` 不设 `XF_DEPLOY_PASS` 就会走密钥认证。

## 服务器上的路径

| 项 | 路径 |
| --- | --- |
| 站点根目录 | `/var/www/xuanfeng` |
| 站点配置 | `/etc/nginx/sites-available/xuanfeng.conf` |
| 启用链接 | `/etc/nginx/sites-enabled/xuanfeng.conf` |
| 访问日志 | `/var/log/nginx/xuanfeng.access.log` |
| 错误日志 | `/var/log/nginx/xuanfeng.error.log` |

## 常用运维命令

```bash
systemctl status nginx          # 服务状态
systemctl reload nginx          # 改配置后热重载
nginx -t                        # 校验配置
tail -f /var/log/nginx/xuanfeng.access.log
```

## 已知约束

- 目前只有 **HTTP (80)**，没有 HTTPS。要上 HTTPS 需要域名解析到这台机器，
  然后 `apt install certbot python3-certbot-nginx && certbot --nginx -d 你的域名`。
  用 IP 自签证书浏览器会告警，不推荐。
- 服务器只有 SSH(2222) 和 HTTP(80) 对外，其余端口未开放。
- nginx 已设为开机自启（`systemctl is-enabled nginx` → `enabled`）。

## 部署过程中踩过的坑（脚本已规避）

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| `bash: unexpected EOF while looking for matching '` | PowerShell → cmd → bash 多层引号被吞 | 远端命令改走 `bash -s` + stdin 脚本文件 |
| `bash: $'sort\r': command not found` | PowerShell 管道给 stdin 时插入 `\r` | 脚本按纯 LF 写盘，用 `cmd /c ... < file` 送 stdin |
| 静态资源 403 / 空白 | `scp -r` 建出的目录权限是 `700` | `find -type d -exec chmod 755`、`-type f -exec chmod 644` |
| `unknown directive "?server"` | `Set-Content -Encoding UTF8` 写入 BOM，nginx 不认 | 配置按无 BOM + LF 写出 |
| 部署脚本中途退出 | 远端 stderr 被 PowerShell 当成 `NativeCommandError` | `$ErrorActionPreference = 'Continue'`，用显式退出码判断 |
