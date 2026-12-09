#nullable enable
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UsbDriverManager
{
    /// <summary>
    /// USB设备信息模型
    /// 实现 INotifyPropertyChanged 用于 WPF DataGrid 双向通知更新
    /// </summary>
    public class UsbDeviceInfo : INotifyPropertyChanged
    {
        private ushort _vid;
        private ushort _pid;
        private string _deviceName = "未知USB设备";
        private string _currentDriverName = "未安装驱动";
        private string _driverVersion = "-";
        private string _driverDate = "-";
        private string _installDate = "-";
        private string _usbSpeed = "待读取";
        private string _driverRegistryKey = "";
        private string _instanceId = "";
        private string _devicePath = "";

        // ================= 新增用于精准匹配的底层特征属性 =================
        private string _deviceClass = "";
        private List<string> _hardwareIds = new();
        private List<string> _compatibleIds = new();

        /// <summary>设备类别 (如 USB, Printer, AndroidUsbDeviceClass)</summary>
        public string DeviceClass
        {
            get => _deviceClass;
            set { _deviceClass = value; OnPropertyChanged(); }
        }

        /// <summary>设备的硬件 ID 列表 (如 USB\VID_04E8&PID_6860)</summary>
        public List<string> HardwareIds
        {
            get => _hardwareIds;
            set { _hardwareIds = value ?? new(); OnPropertyChanged(); }
        }

        /// <summary>设备的兼容 ID 列表 (如 USB\Class_FF&SubClass_42)</summary>
        public List<string> CompatibleIds
        {
            get => _compatibleIds;
            set { _compatibleIds = value ?? new(); OnPropertyChanged(); }
        }
        // =================================================================

        /// <summary>厂商ID（十六进制）</summary>
        public ushort Vid
        {
            get => _vid;
            set { _vid = value; OnPropertyChanged(); }
        }

        /// <summary>产品ID（十六进制）</summary>
        public ushort Pid
        {
            get => _pid;
            set { _pid = value; OnPropertyChanged(); }
        }

        /// <summary>设备名称（中文友好显示）</summary>
        public string DeviceName
        {
            get => _deviceName;
            set { _deviceName = string.IsNullOrWhiteSpace(value) ? "未知USB设备" : value; OnPropertyChanged(); }
        }

        /// <summary>当前驱动服务名（中文友好显示）</summary>
        public string CurrentDriverName
        {
            get => _currentDriverName;
            set { _currentDriverName = string.IsNullOrWhiteSpace(value) ? "未安装驱动" : value; OnPropertyChanged(); }
        }

        /// <summary>驱动版本号，读取自INF内DriverVersion</summary>
        public string DriverVersion
        {
            get => _driverVersion;
            set { _driverVersion = string.IsNullOrWhiteSpace(value) ? "-" : value; OnPropertyChanged(); }
        }

        /// <summary>驱动发布日期，读取自INF内DriverDate（驱动编译打包日期，非系统安装时间）</summary>
        public string DriverDate
        {
            get => _driverDate;
            set { _driverDate = string.IsNullOrWhiteSpace(value) ? "-" : value; OnPropertyChanged(); }
        }

        /// <summary>系统安装日期，DEVPKEY_Device_InstallDate，仅手动安装第三方驱动存在，系统自带驱动一般为空</summary>
        public string InstallDate
        {
            get => _installDate;
            set { _installDate = string.IsNullOrWhiteSpace(value) ? "-" : value; OnPropertyChanged(); }
        }

        /// <summary>USB 传输速率/发布者信息</summary>
        public string UsbSpeed
        {
            get => _usbSpeed;
            set { _usbSpeed = string.IsNullOrWhiteSpace(value) ? "待读取" : value; OnPropertyChanged(); }
        }

        /// <summary>驱动注册表键名（内部使用，不显示在界面）</summary>
        public string DriverRegistryKey
        {
            get => _driverRegistryKey;
            set { _driverRegistryKey = value; OnPropertyChanged(); }
        }

        /// <summary>设备实例ID，设备管理器唯一标识设备，快照备份、硬件ID提取依赖此字段</summary>
        public string InstanceId
        {
            get => _instanceId;
            set { _instanceId = value; OnPropertyChanged(); }
        }

        /// <summary>设备路径，存储InfPath，如 oem123.inf</summary>
        public string DevicePath
        {
            get => _devicePath;
            set { _devicePath = value; OnPropertyChanged(); }
        }

        /// <summary>属性变更通知事件，WPF绑定依赖</summary>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>触发属性变更通知，CallerMemberName自动获取调用属性名</summary>
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}