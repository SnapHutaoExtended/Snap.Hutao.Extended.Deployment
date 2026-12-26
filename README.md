# Snap.Furina.Deployment

Windows 安装器和服务部署示例，维护于 [FurinaChronicle](https://github.com/FurinaChronicle)。安装器以 Snap.Hutao.Remastered.Deployment 的 dcb5ed97f5269396c5f6a7ede330d8a073875ade 为源码基线。

## Windows 安装

安装器使用 Avalonia，在管理员权限下运行。首次安装时，界面要求确认信任 Dakang233 Root CA。安装器校验内嵌公开证书的 SHA-256，将根证书写入本机 Root，将代码签名中间证书写入本机 CA。已经具有该证书链的电脑会直接显示安装或更新操作。

安装清单从 [Snap.Furina.Client.appinstaller](https://hutao.dakang233.com/_assets/Snap.Furina.Client.appinstaller) 获取。安装器核对清单和 MSIX 的包名与签发者，Windows 在 Add-AppxPackage 时验证包签名。发布的 Snap.Furina.Deployment.exe 可直接运行。安装器会检查当前用户的 VCLibs x64 框架是否满足清单要求，并在缺少兼容版本时下载清单中的 Microsoft 签名依赖。

## 部署示例

[服务配置](deploy/README.md)

部署文件仅包含示例值。使用已发布的安装器无需自行搭建服务。
