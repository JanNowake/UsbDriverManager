#nullable enable
using System.Windows.Media;

namespace UsbDriverManager
{
    public class DriverPackageInfo
    {
        public string Name { get; set; } = "未知驱动";
        public string Provider { get; set; } = "未知发布者";
        public string Version { get; set; } = "-";
        public string InstallDate { get; set; } = "-";
        public string ClassName { get; set; } = "-";
        public string InfPath { get; set; } = "";
        public bool IsInstalled { get; set; } = false;

        // 用于 UI 重复项醒目标注的颜色
        public Brush DisplayColor { get; set; } = Brushes.Black;

        // 按照要求的格式显示：[驱动名称](版本号)[发布者](安装日期)"安装位置"
        public override string ToString()
        {
            string showName = string.IsNullOrWhiteSpace(Name) ? "未知驱动" : Name;
            string showVer = string.IsNullOrWhiteSpace(Version) || Version == "-" ? "无版本" : Version;
            string showProv = string.IsNullOrWhiteSpace(Provider) ? "未知发布者" : Provider;
            string showDate = string.IsNullOrWhiteSpace(InstallDate) ? "未知日期" : InstallDate;

            // 安装位置如果太长，截取最后一部分或者全显，这里保留全路径
            return $"[{showName}]({showVer})[{showProv}]({showDate})\"{InfPath}\"";
        }
    }
}