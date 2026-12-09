#nullable enable
using System;
using System.Runtime.InteropServices;

namespace UsbDriverManager.Services
{
    /// <summary>
    /// 封装 libwdi.dll 的 P/Invoke 调用层
    /// 用于处理特殊设备（如 Fastboot/EDL）的 WinUSB 驱动安装
    /// </summary>
    public static class LibWdiService
    {
        // 根据你的项目架构，dll 存放在 LibWdi 文件夹下
        private const string DllName = @"LibWdi\libwdi.dll";

        public enum wdi_error_t
        {
            WDI_SUCCESS = 0,
            WDI_ERROR_IO = -1,
            WDI_ERROR_INVALID_PARAM = -2,
            WDI_ERROR_ACCESS = -3,
            WDI_ERROR_NO_DEVICE = -4,
            WDI_ERROR_NOT_FOUND = -5,
            WDI_ERROR_BUSY = -6,
            WDI_ERROR_TIMEOUT = -7,
            WDI_ERROR_OVERFLOW = -8,
            WDI_ERROR_INTERRUPTED = -9,
            WDI_ERROR_RESOURCE = -10,
            WDI_ERROR_NO_MEM = -11,
            WDI_ERROR_NOT_SUPPORTED = -12,
            WDI_ERROR_INCOMPATIBLE = -13,
            WDI_ERROR_NOT_SIGNED = -14,
            WDI_ERROR_USER_CANCEL = -15,
            WDI_ERROR_CANCELLED = -16
        }

        public enum wdi_driver_type
        {
            WDI_WINUSB = 0,
            WDI_LIBUSBK = 1,
            WDI_LIBUSB0 = 2,
            WDI_USER = 3,
            WDI_NB_DRIVERS = 4
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct wdi_device_info
        {
            public IntPtr next; // struct wdi_device_info *next
            public ushort vid;
            public ushort pid;
            public bool is_composite;
            [MarshalAs(UnmanagedType.LPStr)] public string? desc;
            [MarshalAs(UnmanagedType.LPStr)] public string? driver;
            [MarshalAs(UnmanagedType.LPStr)] public string? device_id;
            [MarshalAs(UnmanagedType.LPStr)] public string? hardware_id;
            [MarshalAs(UnmanagedType.LPStr)] public string? compatible_id;
            [MarshalAs(UnmanagedType.LPStr)] public string? upper_filter;
            public uint driver_version;
            public IntPtr hdev; // HANDLE
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct wdi_options_create_list
        {
            public bool list_all;
            public bool list_hubs;
            public bool trim_whitespaces;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct wdi_options_prepare_driver
        {
            public wdi_driver_type driver_type;
            [MarshalAs(UnmanagedType.LPStr)] public string? vendor_name;
            [MarshalAs(UnmanagedType.LPStr)] public string? device_guid;
            public bool disable_power_management;
            public bool disable_remote_wakeup;
            public bool use_wcid;
            public bool use_separate_wcid;
            public bool use_builtin_wcid;
            public bool use_common_wcid;
            public bool use_custom_wcid;
            public bool use_wcid_without_ms_os_desc;
            public bool use_remote_wakeup;
            public bool use_error_if_not_found;
            public bool use_error_if_not_installed;
            [MarshalAs(UnmanagedType.LPStr)] public string? custom_wcid;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct wdi_options_install_driver
        {
            public IntPtr hWnd;
            public bool install_filter_driver;
            public uint pending_install_timeout;
            public bool use_hostname;
            public bool use_silent;
            public bool use_signed;
            public bool use_composite;
            public bool use_wcid;
            public bool use_wcid_driver;
            [MarshalAs(UnmanagedType.LPStr)] public string? custom_wcid;
        }

        // 导入核心 API
        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern wdi_error_t wdi_create_list(out IntPtr list, ref wdi_options_create_list options);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern wdi_error_t wdi_prepare_driver(ref wdi_device_info pDeviceInfo, [MarshalAs(UnmanagedType.LPStr)] string path, ref wdi_options_prepare_driver options);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern wdi_error_t wdi_install_driver(ref wdi_device_info pDeviceInfo, [MarshalAs(UnmanagedType.LPStr)] string path, ref wdi_options_install_driver options);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern wdi_error_t wdi_destroy_list(IntPtr list);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr wdi_strerror(wdi_error_t err);

        /// <summary>
        /// 获取错误码的中文字符串描述
        /// </summary>
        public static string GetErrorMessage(wdi_error_t err)
        {
            IntPtr ptr = wdi_strerror(err);
            return ptr != IntPtr.Zero ? Marshal.PtrToStringAnsi(ptr) ?? err.ToString() : err.ToString();
        }

        /// <summary>
        /// 为指定 VID/PID 的设备安装 WinUSB 驱动
        /// </summary>
        public static bool InstallWinUsb(ushort vid, ushort pid, string infOutputDir, Action<string>? logAction = null)
        {
            IntPtr list = IntPtr.Zero;
            var optList = new wdi_options_create_list { list_all = false, list_hubs = false, trim_whitespaces = true };

            try
            {
                var err = wdi_create_list(out list, ref optList);
                if (err != wdi_error_t.WDI_SUCCESS)
                {
                    logAction?.Invoke($"[LibWdi] 获取设备列表失败: {GetErrorMessage(err)}");
                    return false;
                }

                IntPtr current = list;
                bool found = false;

                // 遍历 C 语言风格的单链表
                while (current != IntPtr.Zero)
                {
                    var dev = Marshal.PtrToStructure<wdi_device_info>(current);
                    if (dev.vid == vid && dev.pid == pid)
                    {
                        found = true;
                        logAction?.Invoke($"[LibWdi] 找到目标设备: {dev.desc} (VID:{vid:X4} PID:{pid:X4})");

                        // 1. 准备驱动文件 (在当前目录下生成 winusb.inf 等)
                        var optPrepare = new wdi_options_prepare_driver
                        {
                            driver_type = wdi_driver_type.WDI_WINUSB
                        };
                        err = wdi_prepare_driver(ref dev, infOutputDir, ref optPrepare);
                        if (err != wdi_error_t.WDI_SUCCESS)
                        {
                            logAction?.Invoke($"[LibWdi] 准备驱动失败: {GetErrorMessage(err)}");
                            return false;
                        }

                        // 2. 安装驱动
                        var optInstall = new wdi_options_install_driver
                        {
                            use_silent = true,
                            use_signed = true,
                            hWnd = IntPtr.Zero
                        };
                        err = wdi_install_driver(ref dev, infOutputDir, ref optInstall);
                        if (err != wdi_error_t.WDI_SUCCESS)
                        {
                            logAction?.Invoke($"[LibWdi] 安装驱动失败: {GetErrorMessage(err)}");
                            return false;
                        }

                        logAction?.Invoke("[LibWdi] WinUSB 驱动安装成功！");
                        return true;
                    }
                    current = dev.next;
                }

                if (!found)
                {
                    logAction?.Invoke($"[LibWdi] 未找到匹配的设备 VID:{vid:X4} PID:{pid:X4}");
                }
                return false;
            }
            catch (Exception ex)
            {
                logAction?.Invoke($"[LibWdi] 调用发生异常: {ex.Message}");
                return false;
            }
            finally
            {
                if (list != IntPtr.Zero) wdi_destroy_list(list);
            }
        }
    }
}