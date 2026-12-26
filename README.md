# 胡桃延续版安装器 · Snap Hutao Extended Setup

胡桃非官方延续版（Snap Hutao Unofficial Extended，简称 HutaoUE）的 Windows 安装器与服务部署示例，维护于 [SnapHutaoExtended](https://github.com/SnapHutaoExtended)。安装器以 Snap.Hutao.Remastered.Deployment 的 dcb5ed97f5269396c5f6a7ede330d8a073875ade 为源码基线。

## Windows 安装

安装器使用 Avalonia，在管理员权限下运行。首次安装时，界面要求确认信任 Dakang233 Root CA。安装器校验内嵌公开证书的 SHA-256，将根证书写入本机 Root，将代码签名中间证书写入本机 CA。已经具有该证书链的电脑会直接显示安装或更新操作。

安装器从 [胡桃延续版安装清单](https://static-hutao.dakang233.com/_assets/Snap.Hutao.Extended.appinstaller) 获取下载地址。安装器核对清单和 MSIX 的包名与签发者，Windows 在 Add-AppxPackage 时验证包签名。发布的 Snap.Hutao.Extended.Deployment 安装器可直接运行。安装器会检查当前用户的 VCLibs x64 框架是否满足清单要求，并在缺少兼容版本时下载清单中的 Microsoft 签名依赖。

安装器会根据 Windows 的首选界面语言显示简体中文、繁体中文或英文。需要指定语言时，可传入 `--language=zh-CN`、`--language=zh-TW` 或 `--language=en-US`。若已经安装了同版或更高版本，直接启动客户端即可。测试局域网下载见[静态资源说明](deploy/cdn/README.md)。

## 部署示例

[服务配置](deploy/README.md) · [静态资源与更新清单](deploy/cdn/README.md)

部署文件仅包含示例值。使用已发布的安装器无需自行搭建服务。
