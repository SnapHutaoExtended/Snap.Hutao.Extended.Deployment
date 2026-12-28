# Snap.Hutao.Extended.Deployment 开发约定

通用的任务分派、文件写入边界、接口联动和交接要求见[工程手册](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Docs/blob/main/docs/zh/development/engineering/index.md)及[开发与 Agent 协作规范](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Docs/blob/main/docs/zh/development/engineering/collaboration.md)。在多仓工作区可直接读取同级 Docs 仓库中的 `docs/zh/development/engineering/`。本仓库工作见[分发与发布维护](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Docs/blob/main/docs/zh/development/engineering/delivery.md)。

- 安装器、服务部署示例和 CDN 工具有不同的入口与测试，先读对应目录的 README。生产连接信息和密钥只进受控配置，源码里提供可核对的示例。
- 保持安装包身份、证书提示、依赖和更新清单的一致。变更引导安装或数据路径时测试新装及已有数据场景，发布测试使用签名候选包和 Windows Sandbox。
- 更新 R2、正式清单、生产服务和共享入口时由发布负责人按授权执行。切换前检查新旧哈希、完整下载和回滚点，切换后从实际入口复验。
