#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace UsbDriverManager
{
    public static class DriverInstaller
    {
        public static Action<string>? LogCallback { get; set; }

        // 引入 Windows 底层强制更新 API
        [DllImport("newdev.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool UpdateDriverForPlugAndPlayDevicesW(
            IntPtr hwndParent,
            string HardwareId,
            string FullInfPath,
            uint InstallFlags,
            out bool bRebootRequired
        );

        private const uint INSTALLFLAG_FORCE = 0x00000001; // 强制安装

        /// <summary>
        /// 将指定的 INF 驱动包强制绑定到指定的设备（等同于设备管理器中的更新驱动）
        /// </summary>
        public static bool ForceUpdateDriver(string hardwareId, string infPath, out bool needReboot)
        {
            needReboot = false;
            try
            {
                LogCallback?.Invoke($"[驱动变更] 正在尝试为设备 [{hardwareId}] 强制应用驱动: {Path.GetFileName(infPath)}");

                bool result = UpdateDriverForPlugAndPlayDevicesW(
                    IntPtr.Zero,
                    hardwareId,
                    infPath,
                    INSTALLFLAG_FORCE,
                    out needReboot
                );

                if (result)
                {
                    LogCallback?.Invoke($"[驱动变更] 指令执行成功！(需重启: {needReboot})");
                    return true;
                }
                else
                {
                    int err = Marshal.GetLastWin32Error();
                    LogCallback?.Invoke($"[驱动变更] 执行失败，Win32 错误码: {err} (可能该 INF 不兼容此设备)");
                    return false;
                }
            }
            catch (Exception ex)
            {
                LogCallback?.Invoke($"[驱动变更] 异常: {ex.Message}");
                return false;
            }
        }

        // 常规的入库安装（pnputil /add-driver），不直接绑定设备
        public static bool InstallDriver(string infPath)
        {
            if (!File.Exists(infPath)) return false;
            return RunPnputil($"/add-driver \"{infPath}\" /install", "安装驱动入库");
        }

        // 卸载逻辑（保持现状，仅在主动点击“卸载驱动”时使用）
        public static bool UninstallDriver(string infName)
        {
            if (!infName.StartsWith("oem", StringComparison.OrdinalIgnoreCase))
            {
                LogCallback?.Invoke($"[警告] {infName} 是系统内置驱动，禁止卸载！");
                return false;
            }
            return RunPnputil($"/delete-driver {infName} /uninstall /force", "卸载驱动");
        }

        // RunPnputil 方法：
        private static bool RunPnputil(string args, string actionName)
        {
            try
            {
                LogCallback?.Invoke($"[{DateTime.Now:HH:mm:ss}] 正在执行{actionName}: pnputil {args}");
                var psi = new ProcessStartInfo
                {
                    FileName = "pnputil.exe",
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    // 【核心修复】强制指定工作目录，确保能正确读取到绝对路径
                    WorkingDirectory = AppContext.BaseDirectory
                };
                using var p = Process.Start(psi);
                if (p == null) return false;

                string output = p.StandardOutput?.ReadToEnd() ?? "";
                string error = p.StandardError?.ReadToEnd() ?? "";
                p.WaitForExit();

                if (p.ExitCode == 0)
                {
                    LogCallback?.Invoke($"[{DateTime.Now:HH:mm:ss}] {actionName}成功！");
                    return true;
                }
                else
                {
                    LogCallback?.Invoke($"[{DateTime.Now:HH:mm:ss}] {actionName}失败。标准输出: {output} 错误: {error}");
                    return false;
                }
            }
            catch (Exception ex)
            {
                LogCallback?.Invoke($"[{DateTime.Now:HH:mm:ss}] 异常: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 检查指定的 INF 文件是否包含目标硬件 ID（支持 VID/PID 模糊匹配）
        /// </summary>
        /// <param name="infPath">INF 文件的完整路径</param>
        /// <param name="hardwareId">设备的硬件 ID (如 USB\VID_04E8&PID_6860)</param>
        /// <returns>如果包含返回 true</returns>
        public static bool IsHardwareIdSupportedByInf(string infPath, string hardwareId)
        {
            if (!File.Exists(infPath)) return false;

            try
            {
                // 提取硬件 ID 的核心部分，例如从 "USB\VID_04E8&PID_6860\..." 提取出 "VID_04E8&PID_6860"
                string targetVidPid = hardwareId;
                var match = System.Text.RegularExpressions.Regex.Match(hardwareId, @"(VID_[0-9A-Fa-f]{4}&PID_[0-9A-Fa-f]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    targetVidPid = match.Groups[1].Value;
                }

                // 读取 INF 文件的每一行
                var lines = File.ReadAllLines(infPath);
                foreach (var line in lines)
                {
                    string tLine = line.Trim();

                    // 跳过空行和注释行（以 ; 开头）
                    if (string.IsNullOrWhiteSpace(tLine) || tLine.StartsWith(";")) continue;

                    // 在非注释行中查找是否包含目标 VID&PID
                    if (tLine.Contains(targetVidPid, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                LogCallback?.Invoke($"[检查] 读取 INF 文件失败: {ex.Message}");
            }

            return false;
        }
    }
}