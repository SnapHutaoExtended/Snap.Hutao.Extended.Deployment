using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Snap.Hutao.Remastered.Deployment.Models;
using Snap.Hutao.Remastered.Deployment.Services;
using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Snap.Hutao.Remastered.Deployment.ViewModels
{
    public partial class MainWindowViewModel : ViewModelBase
    {
        private readonly CertificateService _certificateService;
        private readonly ApiService _apiService;
        private readonly InstallationService _installationService;

        private bool _isUpdating = false;
        private bool _isInstalled = false;
        private bool _isDownloaded = false;
        private string _localVersion = InstallerText.Checking;
        private string _latestVersion = InstallerText.Fetching;
        private string _status = InstallerText.Preparing;
        private bool _showProgressArea = false;
        private string _progressTitle = InstallerText.Downloading;
        private string _progressText = "0%";
        private double _progressValue = 0;
        private string _actionButtonText = InstallerText.CheckUpdates;
        private bool _isActionButtonEnabled = false;
        private bool _showCancelButton = false;
        private CancellationTokenSource? _downloadCancellationTokenSource;

        public MainWindowViewModel()
        {
            _certificateService = new CertificateService();
            _apiService = new ApiService();
            _installationService = new InstallationService();

            ActionCommand = new AsyncRelayCommand(ExecuteActionAsync);
            CancelCommand = new RelayCommand(ExecuteCancel);

            InitializeAsync();
        }

        public string WindowTitle => InstallerText.WindowTitle;
        public string AppName => InstallerText.AppName;
        public string LocalLabel => InstallerText.LocalLabel;
        public string LatestLabel => InstallerText.LatestLabel;
        public string StatusLabel => InstallerText.StatusLabel;
        public string CancelLabel => InstallerText.Cancel;

        public string DeploymentVersionText { get; } = Assembly.GetEntryAssembly()?.GetName().Version is Version version
            ? $"{InstallerText.WindowTitle} {version.ToString(3)}"
            : InstallerText.WindowTitle;

        /// <summary>
        /// 本地版本
        /// </summary>
        public string LocalVersion
        {
            get => _localVersion;
            set => SetProperty(ref _localVersion, value);
        }

        /// <summary>
        /// 最新版本
        /// </summary>
        public string LatestVersion
        {
            get => _latestVersion;
            set => SetProperty(ref _latestVersion, value);
        }

        /// <summary>
        /// 状态文本
        /// </summary>
        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        /// <summary>
        /// 是否显示进度区域
        /// </summary>
        public bool ShowProgressArea
        {
            get => _showProgressArea;
            set => SetProperty(ref _showProgressArea, value);
        }

        /// <summary>
        /// 进度标题
        /// </summary>
        public string ProgressTitle
        {
            get => _progressTitle;
            set => SetProperty(ref _progressTitle, value);
        }

        /// <summary>
        /// 进度文本
        /// </summary>
        public string ProgressText
        {
            get => _progressText;
            set => SetProperty(ref _progressText, value);
        }

        /// <summary>
        /// 进度值 (0-100)
        /// </summary>
        public double ProgressValue
        {
            get => _progressValue;
            set => SetProperty(ref _progressValue, value);
        }

        /// <summary>
        /// 操作按钮文本
        /// </summary>
        public string ActionButtonText
        {
            get => _actionButtonText;
            set => SetProperty(ref _actionButtonText, value);
        }

        /// <summary>
        /// 操作按钮是否启用
        /// </summary>
        public bool IsActionButtonEnabled
        {
            get => _isActionButtonEnabled;
            set => SetProperty(ref _isActionButtonEnabled, value);
        }

        /// <summary>
        /// 是否显示取消按钮
        /// </summary>
        public bool ShowCancelButton
        {
            get => _showCancelButton;
            set => SetProperty(ref _showCancelButton, value);
        }

        /// <summary>
        /// 操作命令
        /// </summary>
        public ICommand ActionCommand { get; }

        /// <summary>
        /// 取消命令
        /// </summary>
        public ICommand CancelCommand { get; }

        /// <summary>
        /// 初始化应用程序
        /// </summary>
        private async void InitializeAsync()
        {
            try
            {
                Status = InstallerText.CheckingInstallation;
                await CheckInstallationStatusAsync();
            }
            catch (Exception ex)
            {
                Status = string.Format(InstallerText.InitFailed, ex.Message);
            }
        }

        /// <summary>
        /// 检查安装状态
        /// </summary>
        private async Task CheckInstallationStatusAsync()
        {
            try
            {
                string? installedVersion = await _installationService.GetInstalledVersionAsync();
                _isInstalled = installedVersion is not null;
                LocalVersion = installedVersion ?? InstallerText.NotInstalled;
                if (!_certificateService.IsCertificateInstalled())
                {
                    Status = InstallerText.TrustPrompt;
                    ActionButtonText = InstallerText.TrustAndInstall;
                    IsActionButtonEnabled = true;
                    return;
                }

                var versionInfo = await _apiService.GetVersionAndDownloadUrlAsync();
                if (versionInfo.HasValue)
                {
                    LatestVersion = versionInfo.Value.Version;
                }
                else
                {
                    LatestVersion = InstallerText.Unavailable;
                    Status = InstallerText.NoUpdateInfo;
                    ActionButtonText = _isInstalled ? InstallerText.CheckUpdates : InstallerText.Install;
                    IsActionButtonEnabled = true;
                    return;
                }

                if (_isInstalled)
                {
                    if (!VersionHelper.IsVersionLess(LocalVersion, LatestVersion))
                    {
                        Status = InstallerText.UpToDate;
                        ActionButtonText = InstallerText.Launch;
                        _isDownloaded = true;
                    }
                    else
                    {
                        Status = InstallerText.UpdateAvailable;
                        ActionButtonText = InstallerText.CheckUpdates;
                    }
                }
                else
                {
                    Status = InstallerText.Ready;
                    ActionButtonText = InstallerText.Install;
                }

                IsActionButtonEnabled = true;
            }
            catch (Exception ex)
            {
                Status = string.Format(InstallerText.CheckFailed, ex.Message);
                IsActionButtonEnabled = true;
            }
        }

        /// <summary>
        /// 执行操作
        /// </summary>
        private async Task ExecuteActionAsync()
        {
            if (_isUpdating)
                return;

            _isUpdating = true;
            IsActionButtonEnabled = false;

            try
            {
                if (!_certificateService.IsCertificateInstalled())
                {
                    _certificateService.InstallCertificate();
                    await CheckInstallationStatusAsync();
                }

                if (_isDownloaded)
                {
                    await LaunchApplicationAsync();
                }
                else if (!_isInstalled)
                {
                    await DownloadAndInstallAsync();
                }
                else
                {
                    await CheckForUpdatesAsync();
                }
            }
            catch (Exception ex)
            {
                Status = string.Format(InstallerText.TrustFailed, ex.Message);
                ActionButtonText = InstallerText.TrustAndRetry;
                IsActionButtonEnabled = true;
            }
            finally
            {
                _isUpdating = false;
            }
        }

        /// <summary>
        /// 检查更新
        /// </summary>
        private async Task CheckForUpdatesAsync()
        {
            try
            {
                Status = InstallerText.CheckingForUpdates;
                ActionButtonText = InstallerText.CheckingAction;

                var versionInfo = await _apiService.GetVersionAndDownloadUrlAsync();
                if (versionInfo.HasValue)
                {
                    LatestVersion = versionInfo.Value.Version;

                    if (!VersionHelper.IsVersionLess(LocalVersion, LatestVersion))
                    {
                        Status = InstallerText.UpToDate;
                        ActionButtonText = InstallerText.Launch;
                        _isDownloaded = true;
                    }
                    else
                    {
                        Status = string.Format(InstallerText.VersionFound, LatestVersion);

                        await DownloadAndInstallAsync();
                        return;
                    }
                }
                else
                {
                    Status = InstallerText.NoUpdateInfo;
                    ActionButtonText = InstallerText.CheckUpdates;
                }

                IsActionButtonEnabled = true;
            }
            catch (Exception ex)
            {
                Status = string.Format(InstallerText.UpdateFailed, ex.Message);
                ActionButtonText = InstallerText.CheckUpdates;
                IsActionButtonEnabled = true;
            }
        }

        /// <summary>
        /// 下载并安装
        /// </summary>
        private async Task DownloadAndInstallAsync()
        {
            _downloadCancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = _downloadCancellationTokenSource.Token;
            string? tempFilePath = null;
            string? frameworkPath = null;

            try
            {
                ShowProgressArea = true;
                ShowCancelButton = true;
                ActionButtonText = InstallerText.InstallingAction;
                Status = InstallerText.FetchingVersion;

                var versionInfo = await _apiService.GetVersionAndDownloadUrlAsync(cancellationToken);
                if (!versionInfo.HasValue)
                {
                    Status = InstallerText.MissingVersion;
                    ShowProgressArea = false;
                    ShowCancelButton = false;
                    ActionButtonText = _isInstalled ? InstallerText.CheckUpdates : InstallerText.Install;
                    IsActionButtonEnabled = true;
                    return;
                }

                LatestVersion = versionInfo.Value.Version;
                // The descriptor can change between checking and downloading.
                if (_isInstalled && !VersionHelper.IsVersionLess(LocalVersion, LatestVersion))
                {
                    Status = InstallerText.UpToDate;
                    ActionButtonText = InstallerText.Launch;
                    _isDownloaded = true;
                    ShowProgressArea = false;
                    ShowCancelButton = false;
                    IsActionButtonEnabled = true;
                    return;
                }

                string downloadUrl = versionInfo.Value.DownloadUrl;
                FrameworkPackage? framework = versionInfo.Value.Framework;

                if (framework is not null && !await _installationService.HasCompatibleFrameworkAsync(framework.Version))
                {
                    Status = InstallerText.DownloadingFramework;
                    ProgressTitle = InstallerText.DownloadingDependency;
                    ProgressValue = 0;
                    ProgressText = "";
                    frameworkPath = _installationService.GetTempFilePath(".appx");
                    if (!await _apiService.DownloadFileAsync(framework.DownloadUrl, frameworkPath, cancellationToken: cancellationToken))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        throw new InvalidOperationException(InstallerText.FrameworkDownloadFailed);
                    }
                }

                Status = InstallerText.DownloadingPackage;
                ProgressTitle = InstallerText.Downloading;
                ProgressValue = 0;
                ProgressText = "0%";

                tempFilePath = _installationService.GetTempFilePath();
                bool downloadSuccess = await _apiService.DownloadFileAsync(downloadUrl, tempFilePath,
                    (downloaded, total) =>
                    {
                        if (total > 0)
                        {
                            double progress = (downloaded * 100.0) / total;
                            ProgressValue = progress;
                            ProgressText = $"{(int)progress}%";
                        }
                    }, cancellationToken);

                if (!downloadSuccess)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        Status = InstallerText.DownloadCancelled;
                    }
                    else
                    {
                        Status = InstallerText.DownloadFailed;
                    }
                    
                    ShowProgressArea = false;
                    ShowCancelButton = false;
                    ActionButtonText = _isInstalled ? InstallerText.CheckUpdates : InstallerText.Install;
                    IsActionButtonEnabled = true;
                    return;
                }

                ProgressValue = 100;
                ProgressText = "100%";
                ProgressTitle = InstallerText.Installing;
                Status = InstallerText.Installing;
                ShowCancelButton = false;

                bool installSuccess = await _installationService.InstallPackageAsync(tempFilePath, frameworkPath, framework?.Version);

                if (!installSuccess)
                {
                    Status = InstallerText.InstallFailed;
                    ShowProgressArea = false;
                    ShowCancelButton = false;
                    ActionButtonText = _isInstalled ? InstallerText.CheckUpdates : InstallerText.Install;
                    IsActionButtonEnabled = true;
                    return;
                }

                _isDownloaded = true;
                _isInstalled = true;
                LocalVersion = LatestVersion;

                Status = InstallerText.Installed;
                ShowProgressArea = false;
                ShowCancelButton = false;
                ActionButtonText = InstallerText.Launch;
                IsActionButtonEnabled = true;
            }
            catch (OperationCanceledException)
            {
                Status = InstallerText.Cancelled;
                ShowProgressArea = false;
                ShowCancelButton = false;
                ActionButtonText = _isInstalled ? InstallerText.CheckUpdates : InstallerText.Install;
                IsActionButtonEnabled = true;
            }
            catch (Exception ex)
            {
                Status = string.Format(InstallerText.InstallError, ex.Message);
                ShowProgressArea = false;
                ShowCancelButton = false;
                ActionButtonText = _isInstalled ? InstallerText.CheckUpdates : InstallerText.Install;
                IsActionButtonEnabled = true;
            }
            finally
            {
                foreach (string? path in new[] { tempFilePath, frameworkPath })
                {
                    if (path is null)
                    {
                        continue;
                    }

                    try
                    {
                        System.IO.File.Delete(path);
                    }
                    catch (System.IO.IOException) { }
                    catch (UnauthorizedAccessException) { }
                }

                _downloadCancellationTokenSource?.Dispose();
                _downloadCancellationTokenSource = null;
            }
        }

        /// <summary>
        /// 启动应用程序
        /// </summary>
        private async Task LaunchApplicationAsync()
        {
            try
            {
                Status = InstallerText.Launching;
                ActionButtonText = InstallerText.LaunchingAction;
                IsActionButtonEnabled = false;

                bool success = await _installationService.LaunchApplicationAsync();

                if (success)
                {
                    Status = InstallerText.Launched;
                }
                else
                {
                    Status = InstallerText.LaunchFailed;
                }

                ActionButtonText = InstallerText.Launch;
                IsActionButtonEnabled = true;
            }
            catch (Exception ex)
            {
                Status = string.Format(InstallerText.LaunchError, ex.Message);
                ActionButtonText = InstallerText.Launch;
                IsActionButtonEnabled = true;
            }
        }

        /// <summary>
        /// 执行取消操作
        /// </summary>
        private void ExecuteCancel()
        {
            if (_downloadCancellationTokenSource != null && !_downloadCancellationTokenSource.IsCancellationRequested)
            {
                _downloadCancellationTokenSource.Cancel();
                Status = InstallerText.Cancelling;
                IsActionButtonEnabled = false;
            }
            else
            {
                Status = InstallerText.Cancelled;
                ShowProgressArea = false;
                ShowCancelButton = false;
                ActionButtonText = _isInstalled ? InstallerText.CheckUpdates : InstallerText.Install;
                IsActionButtonEnabled = true;
            }
        }

        public async void StartAutoUpdate()
        {
            if (_isUpdating)
                return;

            _isUpdating = true;
            IsActionButtonEnabled = false;
            Status = InstallerText.AutoUpdate;
            if (!_certificateService.IsCertificateInstalled())
            {
                Status = InstallerText.TrustPrompt;
                ActionButtonText = InstallerText.TrustAndInstall;
                IsActionButtonEnabled = true;
                _isUpdating = false;
                return;
            }

            try
            {
                await CheckInstallationStatusAsync();
                if (!Version.TryParse(LatestVersion, out _))
                {
                    return;
                }

                if (_isInstalled && VersionHelper.IsVersionLess(LocalVersion, LatestVersion))
                {
                    Status = InstallerText.AutoUpdating;
                    await DownloadAndInstallAsync();
                }
                else if (!_isInstalled)
                {
                    Status = InstallerText.AutoInstalling;
                    await DownloadAndInstallAsync();
                }
                else
                {
                    Status = InstallerText.NoUpdates;
                    IsActionButtonEnabled = true;
                }
            }
            catch (Exception ex)
            {
                Status = string.Format(InstallerText.AutoUpdateError, ex.Message);
                IsActionButtonEnabled = true;
            }
            finally
            {
                _isUpdating = false;
            }
        }
    }
}
