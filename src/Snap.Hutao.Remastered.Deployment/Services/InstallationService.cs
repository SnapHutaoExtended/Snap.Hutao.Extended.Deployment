using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Snap.Hutao.Remastered.Deployment.Services
{
    /// <summary>
    /// 安装服务类
    /// </summary>
    public class InstallationService
    {
        internal const string PackageName = "Snap.Hutao.Extended";
        internal const string Publisher = "CN=SnapHutaoExtended, OU=SnapHutaoExtended Windows, O=Dakang233";
        private const string InstalledPackageQuery = $"Get-AppxPackage -Name '{PackageName}' | Where-Object {{ $_.Publisher -ceq '{Publisher}' -and $_.Architecture -eq 'X64' }}";
        internal const string FrameworkName = "Microsoft.VCLibs.140.00.UWPDesktop";
        internal const string FrameworkPublisher = "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US";
        internal static readonly Version MinimumFrameworkVersion = new(14, 0, 33728, 0);

        /// <summary>
        /// 获取已安装的版本
        /// </summary>
        /// <returns>已安装的版本字符串，未安装时返回 null。</returns>
        public async Task<string?> GetInstalledVersionAsync()
        {
            try
            {
                // 使用PowerShell命令检查已安装的包
                string command = $"{InstalledPackageQuery} | Select-Object -ExpandProperty Version";
                
                var processStartInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -NonInteractive -EncodedCommand {Convert.ToBase64String(Encoding.Unicode.GetBytes(command))}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using (var process = new Process())
                {
                    process.StartInfo = processStartInfo;
                    process.Start();

                    string output = await process.StandardOutput.ReadToEndAsync();
                    string error = await process.StandardError.ReadToEndAsync();
                    
                    await process.WaitForExitAsync();

                    if (!string.IsNullOrEmpty(error))
                    {
                        Console.WriteLine($"检查安装状态错误: {error}");
                    }

                    if (!string.IsNullOrEmpty(output))
                    {
                        // 解析版本输出
                        string version = output.Trim();
                        if (!string.IsNullOrEmpty(version))
                        {
                            // PowerShell返回的版本格式可能是 "1.19.0.0"，直接返回
                            return version;
                        }
                    }

                    return null;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"检查安装状态失败: {ex.Message}");
                return null;
            }
        }

        public async Task<bool> HasCompatibleFrameworkAsync(Version version)
        {
            string command = $"$ProgressPreference = 'SilentlyContinue'\n$ErrorActionPreference = 'Stop'\n@({GetCompatibleFrameworkQuery(version)}).Count";
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -EncodedCommand {Convert.ToBase64String(Encoding.Unicode.GetBytes(command))}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException(InstallerText.FrameworkCheckFailed);
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            string output = await outputTask;
            string error = await errorTask;
            return process.ExitCode == 0 && error.Length == 0 && int.TryParse(output.Trim(), out int count) && count > 0;
        }

        /// <summary>
        /// 安装MSIX包
        /// </summary>
        /// <param name="packagePath">MSIX包路径</param>
        /// <returns>如果安装成功返回true，否则返回false</returns>
        public async Task<bool> InstallPackageAsync(string packagePath, string? frameworkPath, Version? frameworkVersion)
        {
            try
            {
                if (!File.Exists(packagePath))
                {
                    Console.WriteLine($"包文件不存在: {packagePath}");
                    return false;
                }

                XElement app = ReadPackageManifest(packagePath);
                XElement? identity = app.Element(app.Name.Namespace + "Identity");
                if (identity?.Attribute("Name")?.Value != PackageName
                    || identity.Attribute("Publisher")?.Value != Publisher
                    || identity.Attribute("ProcessorArchitecture")?.Value != "x64")
                {
                    throw new InvalidDataException(InstallerText.IdentityMismatch);
                }

                if (frameworkPath is not null)
                {
                    ValidateFrameworkPackage(frameworkPath, frameworkVersion);
                }

                string escapedPath = packagePath.Replace("'", "''", StringComparison.Ordinal);
                string command = $"Add-AppxPackage -Path '{escapedPath}' -ForceApplicationShutdown -ErrorAction Stop";
                if (frameworkPath is not null && frameworkVersion is not null)
                {
                    string escapedFrameworkPath = frameworkPath.Replace("'", "''", StringComparison.Ordinal);
                    command = $$"""
                        $frameworkPath = '{{escapedFrameworkPath}}'
                        $signature = Get-AuthenticodeSignature -LiteralPath $frameworkPath
                        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -cne '{{FrameworkPublisher}}') {
                            throw 'Microsoft Visual C++ framework package signature is invalid.'
                        }
                        $installed = {{GetCompatibleFrameworkQuery(frameworkVersion)}}
                        $options = @{ Path = '{{escapedPath}}' }
                        if (!$installed) {
                            $options.DependencyPath = @($frameworkPath)
                        } else {
                            $options.ForceApplicationShutdown = $true
                        }
                        Add-AppxPackage @options
                        """;
                }

                command = $$"""
                    $ProgressPreference = 'SilentlyContinue'
                    $ErrorActionPreference = 'Stop'
                    try {
                        {{command}}
                    } catch {
                        [Console]::Error.WriteLine($_.Exception.Message)
                        exit 1
                    }
                    """;

                var processStartInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -NonInteractive -EncodedCommand {Convert.ToBase64String(Encoding.Unicode.GetBytes(command))}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using (var process = new Process())
                {
                    process.StartInfo = processStartInfo;
                    process.Start();

                    Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
                    Task<string> errorTask = process.StandardError.ReadToEndAsync();
                    
                    await process.WaitForExitAsync();
                    string output = await outputTask;
                    string error = await errorTask;

                    if (!string.IsNullOrEmpty(error))
                    {
                        throw new InvalidOperationException(error.Trim());
                    }

                    Console.WriteLine($"安装包输出: {output}");
                    return process.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"安装包失败: {ex.Message}");
                throw;
            }
        }

        private static string GetCompatibleFrameworkQuery(Version version)
        {
            return $$"""
                Get-AppxPackage -Name '{{FrameworkName}}' | Where-Object {
                    $_.IsFramework -and $_.Architecture -eq 'X64' -and $_.Publisher -ceq '{{FrameworkPublisher}}' -and [version]$_.Version -ge [version]'{{version}}'
                }
                """;
        }

        internal static void ValidateFrameworkPackage(string packagePath, Version? version)
        {
            XElement framework = ReadPackageManifest(packagePath);
            XNamespace ns = framework.Name.Namespace;
            XElement? identity = framework.Element(ns + "Identity");
            if (identity?.Attribute("Name")?.Value != FrameworkName
                || identity.Attribute("Publisher")?.Value != FrameworkPublisher
                || identity.Attribute("ProcessorArchitecture")?.Value != "x64"
                || framework.Element(ns + "Properties")?.Element(ns + "Framework")?.Value != "true"
                || !Version.TryParse(identity.Attribute("Version")?.Value, out Version? actualVersion)
                || actualVersion != version || actualVersion < MinimumFrameworkVersion)
            {
                throw new InvalidDataException(InstallerText.FrameworkMismatch);
            }
        }

        private static XElement ReadPackageManifest(string packagePath)
        {
            using ZipArchive archive = ZipFile.OpenRead(packagePath);
            using Stream manifest = archive.GetEntry("AppxManifest.xml")?.Open()
                ?? throw new InvalidDataException(InstallerText.ManifestMissing);
            using XmlReader reader = XmlReader.Create(manifest, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = 256 * 1024,
            });
            return XElement.Load(reader);
        }

        /// <summary>
        /// 启动已安装的应用程序
        /// </summary>
        /// <returns>如果启动成功返回true，否则返回false</returns>
        public async Task<bool> LaunchApplicationAsync()
        {
            try
            {
                // 使用PowerShell命令获取包家族名并启动应用
                string command = $$"""
                    $ProgressPreference = 'SilentlyContinue'
                    $ErrorActionPreference = 'Stop'
                    $package = {{InstalledPackageQuery}}
                    if ($package) {
                        $familyName = $package.PackageFamilyName
                        Start-Process "shell:appsFolder\$familyName!App"
                        return $true
                    }
                    return $false
                    """;

                var processStartInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -NonInteractive -EncodedCommand {Convert.ToBase64String(Encoding.Unicode.GetBytes(command))}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using (var process = new Process())
                {
                    process.StartInfo = processStartInfo;
                    process.Start();

                    string output = await process.StandardOutput.ReadToEndAsync();
                    string error = await process.StandardError.ReadToEndAsync();
                    
                    await process.WaitForExitAsync();

                    if (!string.IsNullOrEmpty(error))
                    {
                        Console.WriteLine($"启动应用错误: {error}");
                        return false;
                    }

                    Console.WriteLine($"启动应用输出: {output}");
                    return process.ExitCode == 0 && output.Trim().ToLower() == "true";
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"启动应用失败: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 创建临时文件路径
        /// </summary>
        /// <param name="extension">文件扩展名</param>
        /// <returns>临时文件路径</returns>
        public string GetTempFilePath(string extension = ".msix")
        {
            string tempPath = Path.GetTempPath();
            string fileName = Path.ChangeExtension(Path.GetRandomFileName(), extension);
            return Path.Combine(tempPath, fileName);
        }
    }
}
