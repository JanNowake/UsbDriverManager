#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace UsbDriverManager
{
    public static class DriverScanner
    {
        /// <summary>
        /// 扫描驱动
        /// </summary>
        /// <param name="directories">要扫描的目录</param>
        /// <param name="targetDevice">目标设备，如果传入 null 则扫描所有可用驱动</param>
        public static List<DriverPackageInfo> ScanDrivers(IEnumerable<string> directories, UsbDeviceInfo? targetDevice = null)
        {
            var result = new List<DriverPackageInfo>();

            Brush[] duplicateColors = new Brush[]
            {
                Brushes.Red, Brushes.Orange, Brushes.Green, Brushes.Blue,
                Brushes.Purple, Brushes.Magenta, Brushes.DarkCyan
            };

            var nameCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var colorIndexDict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int colorCounter = 0;

            foreach (var dir in directories)
            {
                if (!Directory.Exists(dir)) continue;

                var infFiles = Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories);
                foreach (var file in infFiles)
                {
                    var info = ParseInfFile(file);
                    if (info == null) continue;

                    // 【修复核心 1】不能再无脑过滤 Microsoft 了，因为很多通用设备必须用微软驱动
                    // 仅过滤掉明显无效的（如带有 % 占位符未解析的）
                    if (info.Provider.Contains("%")) continue;

                    // ================== 精准匹配逻辑 ==================
                    if (targetDevice != null)
                    {
                        if (!IsDriverCompatible(info, targetDevice, file))
                        {
                            continue; // 不兼容则跳过
                        }
                    }
                    // ====================================================

                    if (nameCount.ContainsKey(info.Name)) nameCount[info.Name]++;
                    else nameCount[info.Name] = 1;

                    result.Add(info);
                }
            }

            // 为重复项赋予颜色
            foreach (var info in result)
            {
                if (nameCount[info.Name] > 1)
                {
                    if (!colorIndexDict.ContainsKey(info.Name))
                    {
                        colorIndexDict[info.Name] = colorCounter % 7;
                        colorCounter++;
                    }
                    info.DisplayColor = duplicateColors[colorIndexDict[info.Name]];
                }
            }

            return result;
        }

        /// <summary>
        /// 【修复核心 2】判断一个 INF 是否适用于给定的设备，极大增强了系统通用驱动的匹配
        /// </summary>
        private static bool IsDriverCompatible(DriverPackageInfo info, UsbDeviceInfo device, string infFilePath)
        {
            string infContent;
            try { infContent = File.ReadAllText(infFilePath); } catch { return false; }

            string infName = info.Name.ToLower();
            string infClass = info.ClassName;
            string devClass = device.DeviceClass;
            string devName = device.DeviceName;

            // 1. 特殊系统通用驱动直达放行 (U盘、复合设备、通用USB类)
            if (devClass.Equals("USB", StringComparison.OrdinalIgnoreCase))
            {
                if (infName == "usb" ||       // USB 复合设备
                    infName == "usbstor" ||   // USB 大容量存储
                    infName == "usbccgp" ||   // 复合设备父节点
                    infName == "winusb" ||    // 通用 WinUSB
                    infName == "usbser")      // USB 串口
                {
                    return true;
                }
            }

            // 2. 蓝牙类放行
            if (devClass.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase) || devName.Contains("蓝牙"))
            {
                if (infName == "bthpan" || infName == "bthenum" || infName == "bthusb")
                    return true;
            }

            // 3. 硬件 ID 绝对匹配 (如 USB\VID_04E8&PID_6860)
            foreach (var hwid in device.HardwareIds)
            {
                if (infContent.Contains(hwid, StringComparison.OrdinalIgnoreCase)) return true;
            }

            // 4. 兼容 ID 匹配 (如 USB\Class_08&SubClass_06)
            foreach (var cid in device.CompatibleIds)
            {
                if (infContent.Contains(cid, StringComparison.OrdinalIgnoreCase)) return true;

                // 模糊匹配：有些 INF 写的是 USB\Class_08&SubClass_06，忽略后面的 Prot 等
                if (cid.Length > 16)
                {
                    string shortCid = cid.Substring(0, 16);
                    if (infContent.Contains(shortCid, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }

            // 5. 厂商 ID (VID) 匹配
            string vidStr = $"VID_{device.Vid:X4}";
            if (infContent.Contains(vidStr, StringComparison.OrdinalIgnoreCase))
            {
                // 如果 INF 的 Class 和设备的 Class 匹配，或者有一个为空，则通过
                if (string.IsNullOrEmpty(infClass) || string.IsNullOrEmpty(devClass) ||
                    infClass.Equals(devClass, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // 6. 兜底：如果设备当前用的就是这个名字的驱动（或者包含这个名字），返回 true
            // 例如设备当前驱动是 usbstor，扫描到了 usbstor.inf
            if (device.CurrentDriverName.Equals(info.Name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static DriverPackageInfo? ParseInfFile(string infPath)
        {
            try
            {
                var info = new DriverPackageInfo
                {
                    InfPath = infPath,
                    Name = Path.GetFileNameWithoutExtension(infPath)
                };

                try { info.InstallDate = File.GetCreationTime(infPath).ToString("yyyy-MM-dd"); } catch { }

                var lines = File.ReadAllLines(infPath);
                bool inVersionSection = false;
                bool inStringsSection = false;
                var stringsDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (var line in lines)
                {
                    string tLine = line.Trim();
                    if (string.IsNullOrWhiteSpace(tLine) || tLine.StartsWith(";")) continue;

                    if (tLine.StartsWith("["))
                    {
                        inVersionSection = tLine.Equals("[Version]", StringComparison.OrdinalIgnoreCase);
                        inStringsSection = tLine.Equals("[Strings]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }

                    if (inVersionSection)
                    {
                        if (tLine.StartsWith("Provider", StringComparison.OrdinalIgnoreCase))
                        {
                            var parts = tLine.Split(new[] { '=' }, 2);
                            if (parts.Length == 2) info.Provider = parts[1].Replace("\"", "").Trim();
                        }
                        else if (tLine.StartsWith("Class", StringComparison.OrdinalIgnoreCase) && !tLine.StartsWith("ClassGuid"))
                        {
                            var parts = tLine.Split(new[] { '=' }, 2);
                            if (parts.Length == 2) info.ClassName = parts[1].Replace("\"", "").Trim();
                        }
                        else if (tLine.StartsWith("DriverVer", StringComparison.OrdinalIgnoreCase))
                        {
                            var parts = tLine.Split(',');
                            if (parts.Length >= 2) info.Version = parts[1].Trim();
                        }
                    }
                    else if (inStringsSection)
                    {
                        var parts = tLine.Split(new[] { '=' }, 2);
                        if (parts.Length == 2)
                        {
                            string key = parts[0].Trim();
                            string val = parts[1].Replace("\"", "").Trim();
                            stringsDict[key] = val;
                        }
                    }
                }

                // 解析 Strings 段中的占位符
                if (info.Provider.StartsWith("%") && info.Provider.EndsWith("%"))
                {
                    string key = info.Provider.Trim('%');
                    if (stringsDict.TryGetValue(key, out string? realProvider))
                        info.Provider = realProvider;
                    else
                        info.Provider = "Microsoft"; // 兜底处理
                }

                if (string.IsNullOrWhiteSpace(info.Version)) info.Version = "-";

                return info;
            }
            catch { return null; }
        }
    }
}