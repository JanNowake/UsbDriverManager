using System.Collections.Generic;

namespace UsbDriverManager
{
    /// <summary>
    /// 设备名 / 驱动服务名 中英映射表
    /// 后续新增品牌、常见驱动，只需在对应字典里补充条目即可。
    /// </summary>
    public static class ChineseMapper
    {
        /// <summary>常见设备描述 → 中文名称</summary>
        private static readonly Dictionary<string, string> DeviceNameMap = new()
        {
            ["USB Composite Device"] = "USB 复合设备",
            ["USB Mass Storage Device"] = "USB 大容量存储设备",
            ["USB Root Hub"] = "USB 根集线器",
            ["USB Root Hub (USB 3.0)"] = "USB 根集线器 (USB 3.0)",
            ["Generic USB Hub"] = "通用 USB 集线器",
            ["SAMSUNG_Android"] = "三星 Android 手机",
            ["Android Phone"] = "Android 手机",
            ["Android Composite ADB Interface"] = "Android ADB 复合接口",
            ["Bluetooth"] = "蓝牙设备",
            ["Wireless Bluetooth"] = "无线蓝牙设备",
            ["Qualcomm HS-USB QDLoader 9008"] = "高通 9008 下载模式接口",
            ["USB Serial Port"] = "USB 串口",
            ["WinUSB Device"] = "WinUSB 通用设备"
        };

        /// <summary>驱动服务名 → 中文友好名称</summary>
        private static readonly Dictionary<string, string> ServiceNameMap = new()
        {
            ["USB"] = "USB 通用驱动",
            ["USBDevice"] = "USB 通用设备驱动",
            ["usbccgp"] = "USB 复合设备驱动 (usbccgp)",
            ["Bluetooth"] = "蓝牙驱动",
            ["BthUSB"] = "蓝牙 USB 驱动",
            ["WinUSB"] = "WinUSB 通用驱动",
            ["winusb"] = "WinUSB 通用驱动",
            ["libusbK"] = "libusbK 通用驱动",
            ["libusb0"] = "libusb0 通用驱动",
            ["androidusb"] = "Android ADB 驱动",
            ["AndroidUsbDeviceClass"] = "Android ADB 驱动",
            ["adb"] = "ADB 调试驱动",
            ["rndismp6"] = "RNDIS 网络共享驱动",
            ["MassStorage"] = "大容量存储驱动",
            ["disk"] = "磁盘存储驱动"
        };

        /// <summary>设备名映射：优先友好名，其次描述名，命中字典则返回中文</summary>
        public static string MapDeviceName(string friendlyName, string deviceDesc)
        {
            string raw = !string.IsNullOrWhiteSpace(friendlyName) ? friendlyName : deviceDesc;
            raw = raw?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(raw)) return "未知USB设备";

            if (DeviceNameMap.TryGetValue(raw, out var cn)) return cn;

            // 模糊匹配：包含关键字即翻译
            foreach (var kv in DeviceNameMap)
            {
                if (raw.Contains(kv.Key, System.StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
            return raw;
        }

        /// <summary>驱动服务名映射为空时返回“未安装驱动”，命中字典返回中文</summary>
        public static string MapServiceName(string serviceName)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return "未安装驱动";
            var s = serviceName.Trim();
            if (ServiceNameMap.TryGetValue(s, out var cn)) return cn;

            foreach (var kv in ServiceNameMap)
            {
                if (s.Contains(kv.Key, System.StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
            return s;
        }
    }
}
