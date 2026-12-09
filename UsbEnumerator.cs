#nullable enable
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace UsbDriverManager
{
    public static class UsbEnumerator
    {
        public static Action<string>? LogCallback { get; set; }
        private static void Log(string msg) => LogCallback?.Invoke(msg);

        #region DEVPROPKEY常量集合
        private static readonly DEVPROPKEY UsbSpeedPropKey = new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 14 };
        private static readonly DEVPROPKEY DevDescPropKey = new DEVPROPKEY { fmtid = new Guid("{A45C254E-DF1C-4EFD-8020-67D146A850E0}"), pid = 2 };
        private static readonly DEVPROPKEY FriendlyNamePropKey = new DEVPROPKEY { fmtid = new Guid("{A45C254E-DF1C-4EFD-8020-67D146A850E0}"), pid = 14 };
        private static readonly Guid GuidUsbDeviceInterface = new Guid("{A5DCBF10-6530-11D2-901F-00C04FB951ED}");
        #endregion

        private class InfInfo
        {
            public string OriginalName { get; set; } = "-";
            public string ProviderName { get; set; } = "-";
            public string DriverVersion { get; set; } = "-";
            public string DriverDate { get; set; } = "-";
        }

        private static Dictionary<string, InfInfo> BuildInfCache()
        {
            var dict = new Dictionary<string, InfInfo>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Log("[信息] 正在获取系统 OEM 第三方驱动信息缓存...");
                try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch { }

                using var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = "pnputil.exe",
                        Arguments = "/enum-drivers",
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }
                };
                process.Start();
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();

                if (string.IsNullOrWhiteSpace(output)) return dict;

                var lines = output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                InfInfo? currentInfo = null;
                string currentOem = "";

                foreach (var line in lines)
                {
                    string tLine = line.Trim();
                    if (string.IsNullOrWhiteSpace(tLine)) continue;

                    var mMatch = Regex.Match(tLine, @"^(?:已发布名称|发布名称|Published Name):\s*(oem\d+\.inf)", RegexOptions.IgnoreCase);
                    if (mMatch.Success)
                    {
                        if (currentInfo != null && !string.IsNullOrEmpty(currentOem))
                            dict[currentOem] = currentInfo;

                        currentOem = mMatch.Groups[1].Value.Trim();
                        currentInfo = new InfInfo();
                        continue;
                    }

                    if (currentInfo == null) continue;

                    var mOrig = Regex.Match(tLine, @"^(?:原始名称|Original Name):\s*(.+)", RegexOptions.IgnoreCase);
                    if (mOrig.Success) { currentInfo.OriginalName = mOrig.Groups[1].Value.Trim(); continue; }

                    var mProv = Regex.Match(tLine, @"^(?:提供程序名称|发布者|Provider Name|Publisher):\s*(.+)", RegexOptions.IgnoreCase);
                    if (mProv.Success) { currentInfo.ProviderName = mProv.Groups[1].Value.Trim(); continue; }

                    var mVer = Regex.Match(tLine, @"^(?:驱动程序版本|驱动版本|Driver Version):\s*(.+)", RegexOptions.IgnoreCase);
                    if (mVer.Success)
                    {
                        string rawVer = mVer.Groups[1].Value.Trim();
                        var dateMatch = Regex.Match(rawVer, @"(\d{1,2}[/-]\d{1,2}[/-]\d{4})\s*(.*)");
                        if (dateMatch.Success)
                        {
                            currentInfo.DriverDate = dateMatch.Groups[1].Value.Trim();
                            currentInfo.DriverVersion = dateMatch.Groups[2].Value.Trim();
                        }
                        else
                        {
                            currentInfo.DriverVersion = rawVer;
                        }
                        continue;
                    }
                }

                if (currentInfo != null && !string.IsNullOrEmpty(currentOem))
                    dict[currentOem] = currentInfo;

                Log($"[信息] 第三方驱动缓存构建完成，共加载 {dict.Count} 个 OEM 驱动");
            }
            catch (Exception ex)
            {
                Log($"[警告] 获取 pnputil 驱动信息失败: {ex.Message}");
            }
            return dict;
        }

        private static (string InfPathName, string ProviderName, string DriverVersion, string DriverDate, string InstallDate) GetDriverInfoFromRegistry(IntPtr hDevSet, ref SP_DEVINFO_DATA devInfo)
        {
            string driverKey = GetRegistryStringProp(hDevSet, ref devInfo, DiSpdrp.DI_SPDRP_DRIVER);
            if (string.IsNullOrWhiteSpace(driverKey)) return ("-", "-", "-", "-", "-");

            try
            {
                using var classKey = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\Class\{driverKey}");
                if (classKey == null) return ("-", "-", "-", "-", "-");

                string ver = classKey.GetValue("DriverVersion")?.ToString() ?? "-";
                string provider = classKey.GetValue("ProviderName")?.ToString() ?? "-";
                string infPathName = classKey.GetValue("InfPath")?.ToString() ?? "-";

                string date = "-";
                string rawDate = classKey.GetValue("DriverDate")?.ToString() ?? "";
                if (!string.IsNullOrEmpty(rawDate))
                {
                    date = rawDate.Split('T')[0];
                }

                string installDate = "-";
                if (infPathName != "-")
                {
                    string fullInfPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", infPathName);
                    if (File.Exists(fullInfPath))
                    {
                        installDate = File.GetCreationTime(fullInfPath).ToString("yyyy-MM-dd HH:mm:ss");
                    }
                }
                return (infPathName, provider, ver, date, installDate);
            }
            catch { return ("-", "-", "-", "-", "-"); }
        }

        public static List<UsbDeviceInfo> EnumerateAllUsbDevices()
        {
            var resultList = new List<UsbDeviceInfo>();
            Log("[枚举] 开始USB设备接口枚举");

            var infCache = BuildInfCache();
            Guid localUsbGuid = GuidUsbDeviceInterface;
            IntPtr hDevInfoSet = SetupDiGetClassDevsW(ref localUsbGuid, null, IntPtr.Zero, DiFlags.DIGCF_PRESENT | DiFlags.DIGCF_DEVICEINTERFACE);

            if (hDevInfoSet == unchecked((IntPtr)0xFFFFFFFF))
            {
                Log($"[错误] SetupDiGetClassDevsW 失败，Win32Err={Marshal.GetLastWin32Error()}");
                return resultList;
            }

            try
            {
                SP_DEVICE_INTERFACE_DATA ifaceData = new SP_DEVICE_INTERFACE_DATA();
                ifaceData.cbSize = Marshal.SizeOf(ifaceData);

                uint index = 0;
                while (SetupDiEnumDeviceInterfaces(hDevInfoSet, IntPtr.Zero, ref localUsbGuid, index, ref ifaceData))
                {
                    index++;
                    uint requiredSize = 0;
                    SetupDiGetDeviceInterfaceDetailW(hDevInfoSet, ref ifaceData, IntPtr.Zero, 0, ref requiredSize, IntPtr.Zero);
                    if (requiredSize <= 0) continue;

                    IntPtr pDetailBuf = Marshal.AllocHGlobal((int)requiredSize);
                    IntPtr pDevInfoData = Marshal.AllocHGlobal(Marshal.SizeOf<SP_DEVINFO_DATA>());
                    try
                    {
                        SP_DEVICE_INTERFACE_DETAIL_DATA_W detailInit = new SP_DEVICE_INTERFACE_DETAIL_DATA_W { cbSize = IntPtr.Size == 8 ? 8 : 5 };
                        Marshal.StructureToPtr(detailInit, pDetailBuf, false);

                        SP_DEVINFO_DATA devInfoData = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf<SP_DEVINFO_DATA>() };
                        Marshal.StructureToPtr(devInfoData, pDevInfoData, false);

                        if (!SetupDiGetDeviceInterfaceDetailW(hDevInfoSet, ref ifaceData, pDetailBuf, requiredSize, ref requiredSize, pDevInfoData))
                            continue;

                        devInfoData = Marshal.PtrToStructure<SP_DEVINFO_DATA>(pDevInfoData);
                        IntPtr pDevicePathStr = pDetailBuf + (IntPtr.Size == 8 ? 8 : 5);
                        string deviceSymbolPath = Marshal.PtrToStringUni(pDevicePathStr) ?? "";

                        if (!ParseVidPid("", deviceSymbolPath, out ushort vid, out ushort pid))
                            continue;

                        string instanceId = GetInstanceId(hDevInfoSet, ref devInfoData);

                        #region 组合驱动信息
                        string originalName = "-";
                        string providerName = "-";
                        string driverVer = "-";
                        string driverDate = "-";
                        string installDate = "-";

                        var regInfo = GetDriverInfoFromRegistry(hDevInfoSet, ref devInfoData);
                        string infPathFromReg = regInfo.InfPathName;

                        if (!string.IsNullOrEmpty(infPathFromReg) && infCache.TryGetValue(infPathFromReg, out var infInfo))
                        {
                            originalName = infInfo.OriginalName;
                            providerName = infInfo.ProviderName;
                            driverVer = infInfo.DriverVersion;
                            driverDate = infInfo.DriverDate;
                        }
                        else
                        {
                            originalName = infPathFromReg;
                            providerName = regInfo.ProviderName;
                            driverVer = regInfo.DriverVersion;
                            driverDate = regInfo.DriverDate;
                        }

                        installDate = regInfo.InstallDate;
                        originalName = string.IsNullOrWhiteSpace(originalName) || originalName == "-" ? "未安装驱动" : StripInfExtension(originalName);
                        if (string.IsNullOrWhiteSpace(driverVer)) driverVer = "-";
                        if (string.IsNullOrWhiteSpace(driverDate)) driverDate = "-";
                        if (string.IsNullOrWhiteSpace(installDate)) installDate = "-";
                        if (string.IsNullOrWhiteSpace(providerName)) providerName = "-";
                        #endregion

                        #region 获取设备名称与属性
                        string friendlyName = GetRegistryStringProp(hDevInfoSet, ref devInfoData, DiSpdrp.DI_SPDRP_FRIENDLYNAME);
                        if (string.IsNullOrWhiteSpace(friendlyName))
                            friendlyName = GetDevicePropertyString(hDevInfoSet, ref devInfoData, FriendlyNamePropKey);

                        string devDesc = GetRegistryStringProp(hDevInfoSet, ref devInfoData, DiSpdrp.DI_SPDRP_DEVICEDESC);
                        if (string.IsNullOrWhiteSpace(devDesc))
                            devDesc = GetDevicePropertyString(hDevInfoSet, ref devInfoData, DevDescPropKey);

                        string showName = "-";
                        if (!string.IsNullOrWhiteSpace(friendlyName) && !IsHardwareId(friendlyName))
                            showName = friendlyName;
                        else if (!string.IsNullOrWhiteSpace(devDesc) && !IsHardwareId(devDesc))
                            showName = devDesc;
                        else
                            showName = "USB 复合设备";

                        if (showName.Contains("USB Composite Device"))
                            showName = showName.Replace("USB Composite Device", "USB 复合设备");
                        if (showName.Contains("USB Mass Storage Device"))
                            showName = showName.Replace("USB Mass Storage Device", "USB 大容量存储设备");

                        string usbSpeed = ReadUsbSpeedProperty(hDevInfoSet, ref devInfoData, UsbSpeedPropKey);
                        string displaySpeed = usbSpeed;
                        if (usbSpeed == "无法获取")
                        {
                            displaySpeed = (string.IsNullOrEmpty(providerName) || providerName == "-") ? "未知" : providerName;
                        }

                        // ================= 核心特征读取 =================
                        string deviceClass = GetRegistryStringProp(hDevInfoSet, ref devInfoData, DiSpdrp.DI_SPDRP_CLASS);
                        List<string> hwIdsList = GetRegistryMultiStringProp(hDevInfoSet, ref devInfoData, DiSpdrp.DI_SPDRP_HARDWARE_ID);
                        List<string> compatIdsList = GetRegistryMultiStringProp(hDevInfoSet, ref devInfoData, DiSpdrp.DI_SPDRP_COMPATIBLE_IDS);
                        // ================================================

                        #endregion

                        // 【修复】补全 DevicePath 属性名
                        UsbDeviceInfo devItem = new UsbDeviceInfo
                        {
                            Vid = vid,
                            Pid = pid,
                            DeviceName = showName,
                            InstanceId = instanceId,
                            DevicePath = infPathFromReg, // 这里必须写 DevicePath =
                            CurrentDriverName = originalName,
                            DriverVersion = driverVer,
                            DriverDate = driverDate,
                            InstallDate = installDate,
                            UsbSpeed = displaySpeed,
                            DeviceClass = deviceClass,
                            HardwareIds = hwIdsList,
                            CompatibleIds = compatIdsList
                        };
                        resultList.Add(devItem);

                        Log($"[加入列表] {showName} | Class:{deviceClass} | 驱动:{originalName} | 实例ID:{instanceId}");
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pDetailBuf);
                        Marshal.FreeHGlobal(pDevInfoData);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(hDevInfoSet);
            }

            Log($"[枚举完成] 共筛选到 {resultList.Count} 个USB设备");
            return resultList;
        }

        #region 辅助工具方法
        private static string StripInfExtension(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            return name.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
        }

        private static bool IsHardwareId(string str)
        {
            if (string.IsNullOrWhiteSpace(str)) return true;
            return Regex.IsMatch(str, @"(VID_|PID_|PCI\\|USB\\|ROOT\\|HID\\|SWD\\)", RegexOptions.IgnoreCase);
        }

        private static string GetInstanceId(IntPtr hDevSet, ref SP_DEVINFO_DATA devInfo)
        {
            uint reqSize = 0;
            SetupDiGetDeviceInstanceIdW(hDevSet, ref devInfo, null, 0, out reqSize);
            if (reqSize == 0) return "-";

            char[] buffer = new char[reqSize];
            if (SetupDiGetDeviceInstanceIdW(hDevSet, ref devInfo, buffer, reqSize, out _))
            {
                string raw = new string(buffer).TrimEnd('\0');
                return string.IsNullOrWhiteSpace(raw) ? "-" : raw;
            }
            return "-";
        }

        private static string GetDevicePropertyString(IntPtr hDevSet, ref SP_DEVINFO_DATA devInfo, DEVPROPKEY propKey)
        {
            bool ok = SetupDiGetDevicePropertyW(hDevSet, ref devInfo, ref propKey, out _, IntPtr.Zero, 0, out uint reqLen);
            if (!ok || reqLen <= 2) return "";

            IntPtr buf = Marshal.AllocHGlobal((int)reqLen);
            try
            {
                if (SetupDiGetDevicePropertyW(hDevSet, ref devInfo, ref propKey, out _, buf, reqLen, out _))
                {
                    string? s = Marshal.PtrToStringUni(buf);
                    if (string.IsNullOrEmpty(s)) return "";
                    int zero = s.IndexOf('\0');
                    if (zero >= 0) s = s.Substring(0, zero);
                    return s.Trim();
                }
                return "";
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        private static string GetRegistryStringProp(IntPtr hDevSet, ref SP_DEVINFO_DATA devInfo, DiSpdrp propId)
        {
            SetupDiGetDeviceRegistryPropertyW(hDevSet, ref devInfo, propId, out _, null, 0, out uint bufLen);
            if (bufLen <= 2) return "";

            char[] buffer = new char[bufLen / 2];
            if (SetupDiGetDeviceRegistryPropertyW(hDevSet, ref devInfo, propId, out _, buffer, bufLen, out _))
            {
                string raw = new string(buffer);
                int zeroPos = raw.IndexOf('\0');
                return zeroPos >= 0 ? raw.Substring(0, zeroPos).Trim() : raw.Trim();
            }
            return "";
        }

        private static List<string> GetRegistryMultiStringProp(IntPtr hDevSet, ref SP_DEVINFO_DATA devInfo, DiSpdrp propId)
        {
            var list = new List<string>();
            SetupDiGetDeviceRegistryPropertyW(hDevSet, ref devInfo, propId, out _, null, 0, out uint bufLen);
            if (bufLen <= 2) return list;

            char[] buffer = new char[bufLen / 2];
            if (SetupDiGetDeviceRegistryPropertyW(hDevSet, ref devInfo, propId, out _, buffer, bufLen, out _))
            {
                string raw = new string(buffer);
                string[] parts = raw.Split('\0', StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    if (!string.IsNullOrWhiteSpace(p)) list.Add(p.Trim());
                }
            }
            return list;
        }

        private static string ReadUsbSpeedProperty(IntPtr hDevSet, ref SP_DEVINFO_DATA devInfo, DEVPROPKEY speedKey)
        {
            bool ok = SetupDiGetDevicePropertyW(hDevSet, ref devInfo, ref speedKey, out _, IntPtr.Zero, 0, out uint reqLen);
            if (!ok || reqLen != 4) return "无法获取";

            IntPtr buf = Marshal.AllocHGlobal((int)reqLen);
            try
            {
                if (!SetupDiGetDevicePropertyW(hDevSet, ref devInfo, ref speedKey, out _, buf, reqLen, out _))
                    return "无法获取";
                uint val = (uint)Marshal.ReadInt32(buf);
                return val switch
                {
                    0 => "低速1.5M",
                    1 => "全速12M (USB1.1)",
                    2 => "高速480M (USB2.0)",
                    3 => "5Gbps (USB3.0)",
                    4 => "10Gbps (USB3.1)",
                    5 => "20Gbps (USB3.2)",
                    _ => $"未知({val})"
                };
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        private static bool ParseVidPid(string rawHwId, string devicePath, out ushort vid, out ushort pid)
        {
            vid = 0; pid = 0;
            string src = string.IsNullOrWhiteSpace(rawHwId) ? devicePath : rawHwId;
            var mVid = Regex.Match(src, @"vid_([0-9A-Fa-f]{4})");
            var mPid = Regex.Match(src, @"pid_([0-9A-Fa-f]{4})");
            if (!mVid.Success || !mPid.Success) return false;
            vid = Convert.ToUInt16(mVid.Groups[1].Value, 16);
            pid = Convert.ToUInt16(mPid.Groups[1].Value, 16);
            return true;
        }
        #endregion

        #region Win32 PInvoke 导入区
        [Flags] internal enum DiFlags : uint { DIGCF_PRESENT = 0x02, DIGCF_DEVICEINTERFACE = 0x10 }
        internal enum DiSpdrp : uint
        {
            DI_SPDRP_DEVICEDESC = 0x00,
            DI_SPDRP_HARDWARE_ID = 0x01,
            DI_SPDRP_COMPATIBLE_IDS = 0x02,
            DI_SPDRP_CLASS = 0x07, // 补充 Class
            DI_SPDRP_DRIVER = 0x09,
            DI_SPDRP_FRIENDLYNAME = 0x0C
        }

        [StructLayout(LayoutKind.Sequential)] internal struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] internal struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public uint Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] internal struct SP_DEVICE_INTERFACE_DETAIL_DATA_W { public int cbSize; }
        [StructLayout(LayoutKind.Sequential)] internal struct DEVPROPKEY { public Guid fmtid; public int pid; }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr SetupDiGetClassDevsW(ref Guid ClassGuid, string? Enumerator, IntPtr hWndParent, DiFlags Flags);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool SetupDiEnumDeviceInterfaces(IntPtr hDevInfo, IntPtr devInfo, ref Guid interfaceClassGuid, uint index, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
        internal static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr hDevInfo, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr detailDataBuffer, uint detailDataBufferSize, ref uint requiredSize, IntPtr devInfoData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr hDevInfo, ref SP_DEVINFO_DATA devInfo, DiSpdrp propertyId, out uint propType, char[]? buffer, uint bufferSize, out uint requiredLen);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool SetupDiGetDevicePropertyW(IntPtr hDevInfo, ref SP_DEVINFO_DATA devInfo, ref DEVPROPKEY propKey, out uint propType, IntPtr buffer, uint bufferSize, out uint requiredLen);
        [DllImport("setupapi.dll", SetLastError = true)]
        internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr hDevInfo);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool SetupDiGetDeviceInstanceIdW(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, [Out] char[]? DeviceInstanceId, uint DeviceInstanceIdSize, out uint RequiredSize);
        #endregion
    }
}