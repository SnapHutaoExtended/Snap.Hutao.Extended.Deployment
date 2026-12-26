# 静态资源与下载清单

## 生成清单

`prepare-feeds.py` 校验安装描述文件的包名、签发者、版本、架构、下载地址和依赖，计算 SHA-256，并把更新清单写入本地目录。脚本不会上传文件。正式版安装器的公开下载地址和签发者保留在校验逻辑中。如果使用自己的发行渠道，请同步修改安装器、发布脚本和安装清单，并签署自己的包。

将签名后的 MSIX、同版本的 `Snap.Hutao.Extended.appinstaller` 和一个签名安装器放入 `release`。在仓库根目录使用 Python 3.11 或更新版本执行以下命令。

```sh
python deploy/cdn/prepare-feeds.py --release ./release --output ./public-feeds
```

若要生成首次下载的资源大小清单，同时提供 `--guide` 和 `--archives`。前者指向客户端的 `StaticResource.cs`，后者指向按类别存放 ZIP 的目录。可用 `--legacy` 指定旧版签名文件所在目录。不同包身份的更新清单必须分开。

先上传带版本号的文件，核验下载结果后再更新清单。仅发布可公开分发的内容。不要将工作目录、用户数据库、配置文件或日志上传到静态站点。

## 兼容旧地址

将 `wrangler.example.toml` 复制为本地的 `wrangler.toml`。替换域名、区域、Worker 名称和 R2 桶名，并同步修改 `legacy.mjs` 及测试中的示例域名。只绑定所需的公开路径。Cloudflare 凭据由本地工具或部署环境管理。

在 `deploy/cdn` 目录运行 `python -B -m unittest discover` 和 `node --test legacy.test.mjs`。
