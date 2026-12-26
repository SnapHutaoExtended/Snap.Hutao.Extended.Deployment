using System;
using System.Linq;
using System.Net.Http;
using System.Xml;
using System.Xml.Linq;
using System.Threading;
using System.Threading.Tasks;
using Snap.Hutao.Extended.Net;
using Snap.Hutao.Remastered.Deployment.Models;

namespace Snap.Hutao.Remastered.Deployment.Services
{
    /// <summary>
    /// API服务类
    /// </summary>
    public class ApiService
    {
        private readonly HttpClient _httpClient;
        private static readonly Uri Descriptor = new("https://static-hutao.dakang233.com/_assets/Snap.Hutao.Extended.appinstaller");

        /// <summary>
        /// 构造函数
        /// </summary>
        public ApiService()
        {
            HttpMessageHandler transport = new HttpClientHandler { AllowAutoRedirect = false };
#if DEBUG
            transport = new DevelopmentAssetHandler { InnerHandler = transport };
#endif
            _httpClient = new HttpClient(transport);
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Snap.Hutao.Extended.Deployment");
        }

        /// <summary>
        /// 获取版本信息和下载URL
        /// </summary>
        /// <returns>包含版本和下载URL的元组，如果失败返回null</returns>
        public async Task<(string Version, string DownloadUrl, FrameworkPackage? Framework)?> GetVersionAndDownloadUrlAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using HttpResponseMessage response = await _httpClient.GetAsync(Descriptor, cancellationToken);
                response.EnsureSuccessStatusCode();
                using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return ReadDescriptor(stream);
            }
            catch (Exception ex) when (ex is HttpRequestException or XmlException || ex is TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                Console.WriteLine($"获取安装清单失败: {ex.Message}");
                return null;
            }
        }

        internal static (string Version, string DownloadUrl, FrameworkPackage? Framework)? ReadDescriptor(System.IO.Stream stream)
        {
            using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = 128 * 1024,
            });
            XElement document = XElement.Load(reader);
            XNamespace ns = document.Name.Namespace;
            XElement? package = document.Element(ns + "MainPackage");
            if (document.Name != ns + "AppInstaller"
                || document.Attribute("Uri")?.Value != Descriptor.AbsoluteUri
                || document.Elements(ns + "MainPackage").Take(2).Count() != 1
                || package?.Attribute("Name")?.Value != InstallationService.PackageName
                || package.Attribute("Publisher")?.Value != InstallationService.Publisher
                || package.Attribute("ProcessorArchitecture")?.Value != "x64"
                || !Version.TryParse(package.Attribute("Version")?.Value, out Version? version)
                || document.Attribute("Version")?.Value != version.ToString()
                || GetAssetUri(package.Attribute("Uri")?.Value, ".msix") is not Uri download)
            {
                return null;
            }

            FrameworkPackage? framework = null;
            XElement? dependencies = document.Element(ns + "Dependencies");
            if (dependencies is not null)
            {
                XElement[] packages = dependencies.Elements().ToArray();
                if (packages.Length != 1)
                {
                    return null;
                }

                XElement dependency = packages[0];
                if (dependency.Name != ns + "Package"
                    || dependency.Attribute("Name")?.Value != InstallationService.FrameworkName
                    || dependency.Attribute("Publisher")?.Value != InstallationService.FrameworkPublisher
                    || dependency.Attribute("ProcessorArchitecture")?.Value != "x64"
                    || !Version.TryParse(dependency.Attribute("Version")?.Value, out Version? frameworkVersion)
                    || frameworkVersion < InstallationService.MinimumFrameworkVersion
                    || GetAssetUri(dependency.Attribute("Uri")?.Value, ".appx") is not Uri frameworkDownload)
                {
                    return null;
                }

                framework = new FrameworkPackage(frameworkVersion, frameworkDownload.AbsoluteUri);
            }

            return (version.ToString(), download.AbsoluteUri, framework);
        }

        private static Uri? GetAssetUri(string? value, string extension)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || uri.Authority != Descriptor.Authority
                || uri.UserInfo.Length != 0
                || uri.Query.Length != 0
                || uri.Fragment.Length != 0
                || !uri.AbsolutePath.StartsWith("/_assets/", StringComparison.Ordinal)
                || !uri.AbsolutePath.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return uri;
        }

        /// <summary>
        /// 获取最新版本
        /// </summary>
        /// <returns>最新版本字符串，如果失败返回null</returns>
        public async Task<string?> GetLatestVersionAsync()
        {
            var result = await GetVersionAndDownloadUrlAsync();
            return result?.Version;
        }

        /// <summary>
        /// 下载文件
        /// </summary>
        /// <param name="url">下载URL</param>
        /// <param name="destinationPath">目标路径</param>
        /// <param name="progressCallback">进度回调函数</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>如果下载成功返回true，否则返回false</returns>
        public async Task<bool> DownloadFileAsync(string url, string destinationPath, Action<long, long>? progressCallback = null, CancellationToken cancellationToken = default)
        {
            try
            {
                Uri? asset = GetAssetUri(url, ".msix") ?? GetAssetUri(url, ".appx");
                if (asset is null)
                {
                    return false;
                }

                await using var output = new System.IO.FileStream(
                    destinationPath, System.IO.FileMode.Create, System.IO.FileAccess.Write,
                    System.IO.FileShare.None, 81920, useAsync: true);
                IProgress<(long Bytes, long Total)>? progress = progressCallback is null
                    ? null
                    : new Progress<(long Bytes, long Total)>(p => progressCallback(p.Bytes, p.Total));
                return await ResumableDownload.CopyAsync(
                    _httpClient, () => new HttpRequestMessage(HttpMethod.Get, asset), output,
                    (_, downloaded, total) => progress?.Report((downloaded, total)),
                    null, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("下载已取消");
                // 删除部分下载的文件
                try
                {
                    if (System.IO.File.Exists(destinationPath))
                    {
                        System.IO.File.Delete(destinationPath);
                    }
                }
                catch { }
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"下载文件失败: {ex.Message}");
                return false;
            }
        }
    }
}
