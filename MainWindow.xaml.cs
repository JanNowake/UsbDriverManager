#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using UsbDriverManager.Services;

namespace UsbDriverManager
{
    public class DownloadInfo
    {
        public string Brand { get; set; } = "";
        public string Category { get; set; } = "";
        public string Url { get; set; } = "";
    }

    public partial class MainWindow : Window
    {
        public ObservableCollection<UsbDeviceInfo> UsbDeviceCollection { get; set; }
        public ObservableCollection<DriverPackageInfo> AvailableDrivers { get; set; }

        private readonly Dictionary<string, DownloadInfo> _downloadDict = new(StringComparer.OrdinalIgnoreCase);

        public MainWindow()
        {
            InitializeComponent();

            UsbDeviceCollection = new ObservableCollection<UsbDeviceInfo>();
            AvailableDrivers = new ObservableCollection<DriverPackageInfo>();

            DgUsbList.ItemsSource = UsbDeviceCollection;
            CbxDriverSelect.ItemsSource = AvailableDrivers;
            // 【修改】卸载列表单独绑定一个集合，避免与扫描驱动混淆
            CbxUninstallSelect.ItemsSource = new ObservableCollection<DriverPackageInfo>();

            UsbEnumerator.LogCallback = AppendLog;
            DriverInstaller.LogCallback = AppendLog;

            LoadLocalCacheDrivers();
            LoadDownloadConfig();
            LoadInstalledOemDrivers(); // 初始化加载已安装的第三方驱动，供卸载
        }

        private void CbxDriverSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CbxDriverSelect.SelectedItem != null)
            {
                CbxUninstallSelect.SelectedItem = null;
            }
        }

        private void AppendLog(string msg)
        {
            Dispatcher.Invoke(() =>
            {
                TxtLog.AppendText($"{DateTime.Now:HH:mm:ss} {msg}\r\n");
                TxtLog.ScrollToEnd();
            });
        }

        private void RefreshUsbList()
        {
            UsbDeviceCollection.Clear();
            var devList = UsbEnumerator.EnumerateAllUsbDevices();
            foreach (var dev in devList) UsbDeviceCollection.Add(dev);
        }

        private void BtnRefreshUsb_Click(object sender, RoutedEventArgs e) => RefreshUsbList();

        private void LoadLocalCacheDrivers()
        {
            string cacheDir = Path.Combine(AppContext.BaseDirectory, "DriverCache");
            if (!Directory.Exists(cacheDir)) Directory.CreateDirectory(cacheDir);

            var list = DriverScanner.ScanDrivers(new[] { cacheDir });
            foreach (var item in list) AvailableDrivers.Add(item);
        }

        /// <summary>
        /// 加载系统中已安装的第三方 oemXX.inf 驱动，专供卸载下拉框使用
        /// </summary>
        private void LoadInstalledOemDrivers()
        {
            try
            {
                var uninstallList = CbxUninstallSelect.ItemsSource as ObservableCollection<DriverPackageInfo>;
                if (uninstallList == null) return;
                uninstallList.Clear();

                // 扫描系统驱动库
                string sysRepo = @"C:\Windows\System32\DriverStore\FileRepository";
                // 实际上只需读 pnputil，但这里用扫描器扫一下并过滤出已安装的
                var allScanned = DriverScanner.ScanDrivers(new[] { sysRepo });

                // 过滤：只保留名字以 oem 开头或者发布者不是 Microsoft 的第三方驱动
                foreach (var drv in allScanned)
                {
                    string fileName = Path.GetFileName(drv.InfPath);
                    if (fileName.StartsWith("oem", StringComparison.OrdinalIgnoreCase) ||
                        !drv.Provider.Equals("Microsoft", StringComparison.OrdinalIgnoreCase))
                    {
                        uninstallList.Add(drv);
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[警告] 加载已安装驱动失败: {ex.Message}");
            }
        }

        private void LoadDownloadConfig()
        {
            // 1. 优先找 exe 同级根目录
            string jsonPath = Path.Combine(AppContext.BaseDirectory, "drivers.json");

            // 2. 如果根目录没找到，去 Drivers 子文件夹里找
            if (!File.Exists(jsonPath))
            {
                jsonPath = Path.Combine(AppContext.BaseDirectory, "Drivers", "drivers.json");
            }

            // 3. 如果还没找到，尝试找当前项目源码目录下的文件（针对开发调试环境）
            if (!File.Exists(jsonPath))
            {
                jsonPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Drivers", "drivers.json");
            }

            // 最后统一判断
            if (!File.Exists(jsonPath))
            {
                AppendLog("[提示] 未找到 drivers.json，启用内置兜底配置。");
                LoadDefaultConfig();
                return;
            }

            // ... 下面是原有的解析逻辑，保持不变 ...

            try
            {
                string content = File.ReadAllText(jsonPath, Encoding.UTF8);
                if (content.Length > 0 && content[0] == '\uFEFF') content = content.Substring(1);

                var matches = Regex.Matches(content,
                    @"""([0-9A-Fa-f]{4})""\s*:\s*\{[^\}]*?""Url""\s*:\s*""([^""]+)""[^\}]*?\}",
                    RegexOptions.Singleline);

                foreach (Match m in matches)
                {
                    string vid = m.Groups[1].Value.ToUpper();
                    string url = m.Groups[2].Value;

                    var matchBrand = Regex.Match(m.Value, @"""Brand""\s*:\s*""([^""]+)""");
                    string brand = matchBrand.Success ? matchBrand.Groups[1].Value : "未知品牌";

                    if (!string.IsNullOrEmpty(url))
                    {
                        _downloadDict[vid] = new DownloadInfo { Brand = brand, Url = url };
                    }
                }

                if (_downloadDict.Count > 0)
                    AppendLog($"[信息] 成功加载驱动下载配置库，共 {_downloadDict.Count} 个品牌。");
                else
                    LoadDefaultConfig();
            }
            catch (Exception ex)
            {
                AppendLog($"[警告] 读取配置失败: {ex.Message}，启用内置兜底。");
                LoadDefaultConfig();
            }
        }

        private void LoadDefaultConfig()
        {
            _downloadDict["04E8"] = new DownloadInfo { Brand = "Samsung (三星)", Url = "https://developer.samsung.com/android-usb-driver" };
            _downloadDict["18D1"] = new DownloadInfo { Brand = "Google (谷歌)", Url = "https://developer.android.com/studio/run/win-usb" };
            _downloadDict["8087"] = new DownloadInfo { Brand = "Intel (英特尔)", Url = "https://www.intel.cn/content/www/cn/zh/download-center/home.html" };
            _downloadDict["22D9"] = new DownloadInfo { Brand = "OPPO / OnePlus", Url = "https://www.oppo.com/cn/service/" };
            _downloadDict["2717"] = new DownloadInfo { Brand = "Xiaomi (小米)", Url = "https://www.mi.com/service/support/" };
            AppendLog("[信息] 已启用内置默认驱动下载配置。");
        }

        private void RefreshDriversFromCache()
        {
            string cacheDir = Path.Combine(AppContext.BaseDirectory, "DriverCache");
            if (!Directory.Exists(cacheDir)) return;

            var list = DriverScanner.ScanDrivers(new[] { cacheDir });
            int addCount = 0;
            foreach (var item in list)
            {
                if (!AvailableDrivers.Any(d => d.InfPath.Equals(item.InfPath, StringComparison.OrdinalIgnoreCase)))
                {
                    AvailableDrivers.Add(item);
                    addCount++;
                }
            }
            if (addCount > 0) AppendLog($"[信息] 自动从缓存加载了 {addCount} 个新驱动。");
        }

        private async void BtnDownloadDriver_Click(object sender, RoutedEventArgs e)
        {
            var selDev = DgUsbList.SelectedItem as UsbDeviceInfo;
            if (selDev == null) { MessageBox.Show("请先选择一个 USB 设备！"); return; }

            string vidHex = selDev.Vid.ToString("X4");

            if (_downloadDict.TryGetValue(vidHex, out var info) && !string.IsNullOrEmpty(info.Url))
            {
                bool isFileUrl = info.Url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                                 info.Url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                                 info.Url.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);

                if (isFileUrl)
                {
                    var result = MessageBox.Show($"识别到品牌: {info.Brand}\n即将为您直接下载并解压驱动包，是否继续？", "文件下载", MessageBoxButton.YesNo);
                    if (result == MessageBoxResult.Yes)
                    {
                        if (DownloadProgressBar != null)
                        {
                            DownloadProgressBar.Visibility = Visibility.Visible;
                            DownloadProgressBar.Value = 0;
                        }

                        string cacheDir = Path.Combine(AppContext.BaseDirectory, "DriverCache");

                        bool success = await DriverDownloader.DownloadAndExtractAsync(info.Url, cacheDir,
                            (progress) =>
                            {
                                if (DownloadProgressBar != null)
                                    Dispatcher.Invoke(() => DownloadProgressBar.Value = progress);
                            },
                            AppendLog);

                        if (DownloadProgressBar != null)
                            DownloadProgressBar.Visibility = Visibility.Collapsed;

                        if (success)
                        {
                            MessageBox.Show("驱动包下载及解压完成！已自动加载到选择驱动列表。", "完成");
                            RefreshDriversFromCache();
                        }
                    }
                }
                else
                {
                    var result = MessageBox.Show($"识别到品牌: {info.Brand}\n分类: {info.Category}\n\n是否打开官方驱动下载页面？", "匹配成功", MessageBoxButton.YesNo);
                    if (result == MessageBoxResult.Yes) OpenUrl(info.Url);
                }
            }
            else
            {
                var result = MessageBox.Show($"未匹配到官方驱动，是否打开必应搜索？", "未匹配", MessageBoxButton.YesNo);
                if (result == MessageBoxResult.Yes)
                {
                    OpenUrl($"https://www.bing.com/search?q=USB+VID_{vidHex}+官方驱动");
                }
            }
        }

        private void OpenUrl(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true }); }
            catch { MessageBox.Show("无法打开网页"); }
        }

        private void BtnOpenDownloader_Click(object sender, RoutedEventArgs e)
        {
            var win = new DownloaderWindow();
            win.Owner = this;
            if (win.ShowDialog() == true)
            {
                // 如果下载管理器下载了解压出驱动，尝试刷新列表
                RefreshDriversFromCache();
            }
        }

        private void BtnScanLocalDriver_Click(object sender, RoutedEventArgs e)
        {
            AvailableDrivers.Clear();
            CbxDriverSelect.Items.Refresh();

            var selDev = DgUsbList.SelectedItem as UsbDeviceInfo;

            if (selDev != null)
                AppendLog($"开始扫描设备 {selDev.DeviceName} (Class: {selDev.DeviceClass}) 的专属驱动...");
            else
                AppendLog("未选择设备，开始扫描系统全盘可用驱动...");

            var dirs = new List<string> { @"C:\Windows\System32\DriverStore\FileRepository" };
            var scanResults = DriverScanner.ScanDrivers(dirs, selDev);

            foreach (var info in scanResults)
            {
                AvailableDrivers.Add(info);
            }

            AppendLog($"扫描完成，找到 {scanResults.Count} 个匹配驱动，已更新到下拉列表。");
        }

        private void BtnSwitchDriver_Click(object sender, RoutedEventArgs e)
        {
            var selDev = DgUsbList.SelectedItem as UsbDeviceInfo;
            if (selDev == null) { MessageBox.Show("请先在列表中选择设备！"); return; }

            if (CbxDriverSelect.SelectedItem is not DriverPackageInfo driverItem)
            {
                if (MessageBox.Show("您未选择任何驱动，是否仅对当前设备进行快照备份？", "仅快照", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    try { DriverSnapshot.SaveSnapshot(selDev, selDev.DevicePath); MessageBox.Show("快照完成！"); }
                    catch (Exception ex) { MessageBox.Show($"快照失败: {ex.Message}"); }
                }
                return;
            }

            string targetInfPath = driverItem.InfPath;
            string driverDisplayName = driverItem.Name;

            try
            {
                DriverSnapshot.SaveSnapshot(selDev, selDev.DevicePath);
                AppendLog($"[切换] 已保存快照，准备将设备 {selDev.DeviceName} 的驱动变更为 {driverDisplayName}");

                string instanceId = selDev.InstanceId;
                string[] parts = instanceId.Split('\\');
                string hardwareId = parts.Length >= 2 ? $"{parts[0]}\\{parts[1]}" : instanceId;

                if (!DriverInstaller.IsHardwareIdSupportedByInf(targetInfPath, hardwareId))
                {
                    var warnResult = MessageBox.Show(
                        $"警告：检测到目标驱动文件 ({Path.GetFileName(targetInfPath)}) 中，\n" +
                        $"并未包含当前设备的硬件 ID ({hardwareId})。\n\n" +
                        $"强行安装极大概率会失败（出现错误码 259）。\n" +
                        $"是否仍要尝试强制安装？",
                        "兼容性预检", MessageBoxButton.YesNo, MessageBoxImage.Warning);

                    if (warnResult == MessageBoxResult.No) return;
                }

                if (DriverInstaller.ForceUpdateDriver(hardwareId, targetInfPath, out bool needReboot))
                {
                    MessageBox.Show($"驱动已成功切换为: {driverDisplayName}\n请观察设备管理器。", "切换成功");
                    RefreshUsbList();
                }
                else
                {
                    MessageBox.Show("驱动切换失败！请检查日志。可能该驱动与设备硬件ID不匹配。", "切换失败");
                }
            }
            catch (Exception ex) { MessageBox.Show($"切换异常: {ex.Message}"); }
        }

        private void BtnRollback_Click(object sender, RoutedEventArgs e)
        {
            var selDev = DgUsbList.SelectedItem as UsbDeviceInfo;
            if (selDev == null) { MessageBox.Show("请选择设备！"); return; }

            var snapshots = DriverSnapshot.GetAllSnapshots(selDev.InstanceId);
            if (snapshots.Count == 0) { MessageBox.Show("该设备没有历史快照记录！"); return; }

            var snapshotWindow = new SnapshotWindow(snapshots);
            snapshotWindow.Owner = this;

            if (snapshotWindow.ShowDialog() == true && snapshotWindow.SelectedSnapshot != null)
            {
                var targetSnap = snapshotWindow.SelectedSnapshot;

                try
                {
                    AppendLog($"[回滚] 准备将设备驱动回滚至: {targetSnap.SnapshotTime} (原驱动: {targetSnap.OriginalServiceName})");

                    string targetInfPath = targetSnap.OriginalInfPath;

                    if (string.IsNullOrEmpty(targetInfPath) || targetInfPath == "-")
                    {
                        if (targetSnap.OriginalServiceName.Equals("wpdmtp", StringComparison.OrdinalIgnoreCase) ||
                            targetSnap.OriginalServiceName.Equals("usb", StringComparison.OrdinalIgnoreCase) ||
                            targetSnap.OriginalServiceName.Equals("usbstor", StringComparison.OrdinalIgnoreCase))
                        {
                            MessageBox.Show("该快照记录的是 Windows 核心内置驱动。\n无法通过程序直接回滚到内置驱动，建议在设备管理器中右键设备 -> 卸载设备 -> 勾选“尝试删除此设备的驱动程序” -> 拔插设备让系统自动恢复。", "无法直接回滚系统驱动");
                            return;
                        }

                        string infDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
                        var possibleInfs = Directory.GetFiles(infDir, "*.inf");
                        bool found = false;
                        foreach (var f in possibleInfs)
                        {
                            string content = File.ReadAllText(f);
                            if (content.Contains($"={targetSnap.OriginalServiceName}", StringComparison.OrdinalIgnoreCase))
                            {
                                targetInfPath = f;
                                found = true;
                                break;
                            }
                        }

                        if (!found)
                        {
                            MessageBox.Show($"未在系统中找到原驱动 ({targetSnap.OriginalServiceName}) 的 INF 文件，无法回滚。", "文件丢失");
                            return;
                        }
                    }

                    if (!targetInfPath.Contains("\\"))
                    {
                        targetInfPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", targetInfPath);
                    }

                    string instanceId = selDev.InstanceId;
                    string[] parts = instanceId.Split('\\');
                    string hardwareId = instanceId;
                    if (parts.Length >= 2) hardwareId = $"{parts[0]}\\{parts[1]}";

                    if (DriverInstaller.ForceUpdateDriver(hardwareId, targetInfPath, out bool needReboot))
                    {
                        MessageBox.Show("驱动回滚成功！请观察设备管理器变化。");
                        RefreshUsbList();
                    }
                    else
                    {
                        MessageBox.Show("回滚失败，可能是目标 INF 已损坏或与设备不匹配。");
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"回滚发生异常: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 安装本地文件按钮：打开文件选择框，支持 INF、EXE、MSI 等多种格式
        /// </summary>
        private void BtnInstallDriver_Click(object sender, RoutedEventArgs e)
        {
            // 【优化点】修改 Filter，支持更多常见可执行和安装类型
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择要安装的驱动或安装包",
                Filter = "所有可安装文件 (*.inf;*.exe;*.msi;*.cab)|*.inf;*.exe;*.msi;*.cab|INF 驱动文件 (*.inf)|*.inf|安装程序 (*.exe;*.msi)|*.exe;*.msi|所有文件 (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                string selectedFile = Path.GetFullPath(dialog.FileName);
                string extension = Path.GetExtension(selectedFile).ToLower();

                try
                {
                    // 1. 如果是 INF 文件，走底层入库逻辑
                    if (extension == ".inf")
                    {
                        if (DriverInstaller.InstallDriver(selectedFile))
                        {
                            MessageBox.Show("INF 驱动安装成功！已加载到列表中。", "完成");

                            // 将当前选择的 INF 及其同目录下的驱动加入下拉列表
                            string? dir = Path.GetDirectoryName(selectedFile);
                            if (!string.IsNullOrEmpty(dir))
                            {
                                var list = DriverScanner.ScanDrivers(new[] { dir });
                                foreach (var d in list)
                                    if (!AvailableDrivers.Any(x => x.InfPath.Equals(d.InfPath, StringComparison.OrdinalIgnoreCase)))
                                        AvailableDrivers.Add(d);
                            }
                            // 顺便刷新卸载列表
                            LoadInstalledOemDrivers();
                        }
                        else
                        {
                            MessageBox.Show("INF 安装失败，请查看日志。", "错误");
                        }
                    }
                    // 2. 如果是 EXE 或 MSI，调用系统的安装程序
                    else if (extension == ".exe" || extension == ".msi")
                    {
                        var result = MessageBox.Show($"检测到安装程序：{Path.GetFileName(selectedFile)}\n是否立即运行该安装程序？", "运行安装包", MessageBoxButton.YesNo, MessageBoxImage.Question);
                        if (result == MessageBoxResult.Yes)
                        {
                            var psi = new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = selectedFile,
                                UseShellExecute = true // 使用系统外壳打开（如果是 MSI，会自动调用 Windows Installer）
                            };
                            System.Diagnostics.Process.Start(psi);
                            AppendLog($"[安装] 已启动外部安装程序: {Path.GetFileName(selectedFile)}");
                        }
                    }
                    // 3. 其他格式（如 CAB），提示用户不支持直接调用
                    else
                    {
                        MessageBox.Show($"暂不支持直接安装 {extension} 格式的文件。\n请将其解压后，选择内部的 .inf 文件进行安装。", "不支持的格式");
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"执行安装时发生异常：{ex.Message}", "异常");
                }
            }
        }

        private void BtnUninstallDriver_Click(object sender, RoutedEventArgs e)
        {
            var selDriver = CbxUninstallSelect.SelectedItem as DriverPackageInfo;
            if (selDriver == null) { MessageBox.Show("请选择驱动！"); return; }

            if (MessageBox.Show($"确定卸载驱动 {selDriver.Name} 吗？", "警告", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                if (DriverInstaller.UninstallDriver(Path.GetFileName(selDriver.InfPath)))
                {
                    (CbxUninstallSelect.ItemsSource as ObservableCollection<DriverPackageInfo>)?.Remove(selDriver);
                    MessageBox.Show("卸载成功！");
                    RefreshUsbList();
                }
            }
        }
    }
}