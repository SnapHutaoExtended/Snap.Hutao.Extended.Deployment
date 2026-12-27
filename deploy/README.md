# 服务部署示例

这些文件演示如何在同一台开发机上连接反向代理、业务服务和 API。安装 Windows 客户端不需要运行这些服务。示例不包含服务端发行包、私钥、数据库或邮件凭据。

从 [Snap.Hutao.Extended.Server](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Server) 获取通行证与云服务源码，从 [Snap.Hutao.Extended.API](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.API) 获取公共 API 源码。两个服务分别构建和配置，所需参数请对照各自仓库中的 `.env.example`。

## 检查配置

在 `deploy` 目录中打开 PowerShell。以下命令只复制缺少的模板，保留已存在的本地配置。模板里的密钥均留空，可以在未填写凭据时验证 Compose 文件结构。检查过程不会启动容器。

```powershell
if (-not (Test-Path -LiteralPath ./config)) {
    New-Item -ItemType Directory -Path ./config | Out-Null
}
Get-ChildItem -LiteralPath ./examples -Filter '*.env.example' | ForEach-Object {
    $target = Join-Path ./config $_.BaseName
    if (-not (Test-Path -LiteralPath $target)) {
        Copy-Item -LiteralPath $_.FullName -Destination $target
    }
}
docker compose -f compose.example.yaml config --quiet
```

实际部署前请按服务端版本补齐配置。示例中的连接字符串、认证密钥和邮件密码均为空。请确保两个服务的 JWT 配置相匹配。

实际部署时，把 `compose.example.yaml` 和 `hutao.nginx.example.conf` 复制为本地的 `compose.yaml` 和 `hutao.nginx.conf`。示例域名使用 `example.org`。请将域名、TLS 证书、服务镜像和信任的代理地址替换为自己部署所用的值。

| 组件 | 本机示例 | 配置方式 |
| --- | --- | --- |
| 业务服务 | `127.0.0.1:18080` | `config/cloud.env` |
| API | `127.0.0.1:18081` | `config/api.env` |
| MySQL | 仅容器网络 | `config/mysql.env` |
| Redis | 仅容器网络 | 由 Compose 创建 |
| SMTP | 使用自己的服务商 | `config/smtp.env` |

## 准备本地环境

1. 准备与项目版本一致的服务端发布目录。将业务服务放在 `build/cloud/publish/`，API 放在 `build/api/publish/`。将 [Cloud.Dockerfile](Cloud.Dockerfile) 复制为 `build/cloud/Dockerfile`，将 [Api.Dockerfile](Api.Dockerfile) 复制为 `build/api/Dockerfile`。也可以使用预构建镜像。
2. 为 MySQL 设置独立的 `MYSQL_ROOT_PASSWORD` 和 `MYSQL_PASSWORD`。在服务端配置中填写匹配的连接信息、签名密钥和发信设置。示例数据库和应用用户只用于新环境。在已有环境中更换 Compose 项目名、数据路径或数据库账号之前请备份数据。
3. 根据 Compose 中的只读挂载准备资源，给需要持久化的目录授予对应容器用户的权限。镜像策略为 `never`，需要提前准备基础服务镜像，并构建或导入应用镜像。可以通过 `HUTAO_CLOUD_IMAGE` 和 `HUTAO_API_IMAGE` 覆盖示例标签。
4. 示例 Nginx 配置应包含在 `http` 块中。提供自己的 TLS 证书链和私钥。后端只绑定本机回环地址。将 `HUTAO_TRUSTED_PROXY` 设置为后端实际看到的反向代理地址，避免信任任意客户端传入的转发头。
5. 通过 `docker compose config --quiet` 和 `nginx -t` 验证本地配置，再启动服务。本地配置、密钥、构建目录和卷数据都不要提交到 Git。

[静态资源与下载清单](cdn/README.md)包含 CDN 路由与发布工具的用法。

## 元数据

业务服务需要挂载 [Snap.Metadata](https://github.com/SnapHutaoExtended/Snap.Metadata) 中的游戏元数据快照，目录结构和校验要求见[服务端元数据说明](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Server#server-metadata-snapshots)。另需为 API 提供只读的 `data/yae/metadata.pb`，文件应与目标游戏版本和服务端读取格式一致。替换前请保留自己的备份。

## 邮件

默认通过 `config/smtp.env` 配置 SMTP。使用 Resend 时，在 `config/resend.env` 中填写自己的发件地址、名称和 API 密钥，然后启用 `App__Resend__Enabled`。仅在本机配置中保存密钥。

默认由容器直连邮件服务。如果部署环境要求出站代理，可将 `App__Resend__ProxyAddress` 设置为自己的代理地址。切换发信方式后，先验证容器配置，再用测试邮箱检查投递结果。

## 壁纸

默认由 API 直连官方站点。需要在 Windows 宿主机更新目录时，请参照 [API 壁纸目录部署说明](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.API/tree/main/deployment#壁纸目录)，把三份 JSON 写到 `data/wallpapers`，并为 Compose 设置 `HUTAO_WALLPAPER_DIRECTORY=/var/lib/hutao/wallpapers`。容器只读访问目录，图片仍从官方 CDN 获取。
