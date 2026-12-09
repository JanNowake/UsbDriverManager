#nullable enable
using System;
using System.IO;
using System.Windows;
using System.Threading.Tasks;
using UsbDriverManager.Services;

namespace UsbDriverManager
{
    public partial class DownloaderWindow : Window
    {
        public DownloaderWindow()
        {
            InitializeComponent();
            // 默认保存到 DriverCache
            TxtSavePath.Text = Path.Combine(AppContext.BaseDirectory, "DriverCache");
            if (!Directory.Exists(TxtSavePath.Text)) Directory.CreateDirectory(TxtSavePath.Text);
        }

        private void BtnSelectPath_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog();
            if (dialog.ShowDialog() == true)
            {
                TxtSavePath.Text = dialog.FolderName;
            }
        }

        private async void BtnStartDownload_Click(object sender, RoutedEventArgs e)
        {
            string url = TxtUrl.Text.Trim();
            string saveDir = TxtSavePath.Text.Trim();

            if (string.IsNullOrEmpty(url) || !url.StartsWith("http"))
            {
                MessageBox.Show("请输入有效的 HTTP 直链地址！", "提示");
                return;
            }

            BtnStartDownload.IsEnabled = false;
            TxtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] 开始下载任务...\n");

            try
            {
                // 调用我们已有的下载服务
                bool success = await DriverDownloader.DownloadAndExtractAsync(url, saveDir,
                    (progress) =>
                    {
                        Dispatcher.Invoke(() => PbDownload.Value = progress);
                    },
                    (log) =>
                    {
                        Dispatcher.Invoke(() => {
                            TxtLog.AppendText(log + "\n");
                            TxtLog.ScrollToEnd();
                        });
                    });

                if (success)
                {
                    MessageBox.Show("下载完成！如有解压文件已放入保存目录。", "完成");
                    this.DialogResult = true; // 返回 true 通知主窗口刷新
                    this.Close();
                }
                else
                {
                    MessageBox.Show("下载失败，请查看日志。", "失败");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"下载发生异常: {ex.Message}");
            }
            finally
            {
                BtnStartDownload.IsEnabled = true;
            }
        }
    }
}