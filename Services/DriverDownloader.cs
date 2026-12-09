#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Downloader;

namespace UsbDriverManager.Services
{
    /// <summary>
    /// 驱动包下载与解压服务
    /// </summary>
    public static class DriverDownloader
    {
        /// <summary>
        /// 异步下载驱动包，并自动解压到指定缓存目录
        /// </summary>
        /// <param name="url">下载直链</param>
        /// <param name="saveDir">保存及解压的目录 (如 DriverCache)</param>
        /// <param name="progressAction">下载进度回调 (0-100)</param>
        /// <param name="logAction">日志回调</param>
        public static async Task<bool> DownloadAndExtractAsync(string url, string saveDir, Action<double> progressAction, Action<string> logAction)
        {
            try
            {
                if (!Directory.Exists(saveDir))
                    Directory.CreateDirectory(saveDir);

                // 从 URL 中提取文件名
                string fileName = Path.GetFileName(new Uri(url).LocalPath);
                if (string.IsNullOrEmpty(fileName)) fileName = "driver_package.zip";
                string filePath = Path.Combine(saveDir, fileName);

                logAction($"[下载] 开始下载: {fileName}");

                // 配置 Downloader 库
                var downloadOpt = new DownloadConfiguration()
                {
                    ChunkCount = 8, // 8线程下载
                    ParallelDownload = true
                };

                var downloader = new DownloadService(downloadOpt);

                // 绑定进度事件
                downloader.DownloadProgressChanged += (s, e) =>
                {
                    // 回调百分比进度
                    progressAction?.Invoke(e.ProgressPercentage);
                };

                // 开始异步下载
                await downloader.DownloadFileTaskAsync(url, filePath);

                logAction($"[下载] 下载完成，文件保存在: {filePath}");

                // 如果是 ZIP 压缩包，自动解压
                if (filePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    logAction("[解压] 正在自动解压驱动包...");
                    string extractPath = Path.Combine(saveDir, Path.GetFileNameWithoutExtension(fileName));

                    if (Directory.Exists(extractPath))
                        Directory.Delete(extractPath, true);

                    ZipFile.ExtractToDirectory(filePath, extractPath);
                    logAction($"[解压] 解压成功，目录: {extractPath}");

                    // 解压完成后，可以直接删除原 ZIP 包，节省空间
                    File.Delete(filePath);
                }
                else if (filePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || filePath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                {
                    logAction("[提示] 下载的是安装程序，请根据需要手动双击安装或使用内置提取逻辑。");
                }

                return true;
            }
            catch (Exception ex)
            {
                logAction($"[下载异常] {ex.Message}");
                return false;
            }
        }
    }
}