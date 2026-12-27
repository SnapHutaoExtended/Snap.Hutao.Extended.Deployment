# 胡桃延续版安装器 · Snap Hutao Extended Setup

胡桃非官方延续版（Snap Hutao Unofficial Extended，简称 HutaoUE）的 Windows 安装器与服务部署示例，维护于 [SnapHutaoExtended](https://github.com/SnapHutaoExtended)。安装器以 Snap.Hutao.Remastered.Deployment 的 dcb5ed97f5269396c5f6a7ede330d8a073875ade 为源码基线。

[下载安装器](https://docs.hutao.dakang233.com/zh/download) · [GitHub 备用下载](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Static/releases/latest) · [证书与安装说明](https://docs.hutao.dakang233.com/zh/quick-start) · [问题反馈](https://docs.hutao.dakang233.com/zh/statements/bug-report)

[源码与仓库](https://docs.hutao.dakang233.com/zh/development/repositories) · [Windows 客户端](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended) · [公共 API](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.API) · [通行证与云服务](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Server) · [文档源码](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Docs)

首次安装需要管理员权限。请先核验并确认信任 Dakang233 Root CA。安装器会向本机证书存储安装公开的根证书和代码签名中间证书，信任范围覆盖本机所有用户。

## 本地构建

在安装器仓库根目录使用 .NET 10 SDK 或更高版本构建 Windows x64 程序。

```powershell
dotnet build src/Snap.Hutao.Extended.Deployment.slnx -c Debug -p:DisableTransitiveFrameworkReferenceDownloads=true
dotnet publish src/Snap.Hutao.Extended.Deployment/Snap.Hutao.Extended.Deployment.csproj -c Release -r win-x64 -p:DisableTransitiveFrameworkReferenceDownloads=true
```

默认发布输出位于 `src/Snap.Hutao.Extended.Deployment/bin/Release/net10.0/win-x64/publish`。输出文件名为 `Snap.Hutao.Extended.Deployment.exe`。构建步骤不包含生产签名。

## 部署示例

[服务配置](deploy/README.md) · [静态资源与更新清单](deploy/cdn/README.md)

部署文件仅包含示例值。使用已发布的安装器无需自行搭建服务。
