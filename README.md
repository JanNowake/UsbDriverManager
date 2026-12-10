# USB 驱动管理器 (USB Driver Manager)

一个基于 WPF (.NET 8) 开发的轻量级、免安装的 USB 驱动管理工具。旨在解决 Windows(x64) 下 USB 设备（如安卓手机、开发板、打印机等）驱动难以安装、切换和回滚的痛点。

## ✨ 核心功能
- **精准识别**：读取底层硬件 ID、兼容 ID 及 Class 类别，精准匹配设备。
- **一键强制切换**：无需在设备管理器中繁琐操作，直接调用底层 API 强制挂载指定 INF 驱动。
- **安全快照与回滚**：切换驱动前自动保存当前驱动状态，随时可以回滚至历史驱动，提供后悔药。
- **独立下载器**：内置多线程下载管理器，支持带 Token 的动态无后缀直链下载。
- **官方引导**：内置数百个主流品牌 (VID) 的官方驱动下载链接引导（基于 `drivers.json`）。

## 🚀 如何使用
1. 在右侧 [Releases](../../releases) 页面下载最新版本的 `USB驱动管理器win-x64.zip`。
2. 解压到一个固定文件夹（建议路径不要有特殊字符或空格）。
3. **右键以管理员身份运行** `USB驱动管理器.exe`（安装和切换驱动必须要有管理员权限）。
4. 插上 USB 设备，点击“刷新USB设备”即可开始使用。

## 🛠️ 编译说明
- 开发环境：Visual Studio 2026 / .NET 8 SDK
- 依赖项：'libwdi.dll'(1.5.1) - [Pete Batard] -"https://github.com/pbatard/libwdi" (用于特殊模式下安装 WinUSB 驱动，采用了动态链接（DLL）方式, 采用LGPL v3 许可证)
- 其它开源库：'Downloader'（7.1.0）- [Behzad Khosravifar] - "https://github.com/bezzad/Downloader"（用于实现多线程下载功能，采用 MIT 许可证）。
- 语言 ：C# （.NET 8）

## 📄 开源协议
本项目采用 [MIT](LICENSE) 协议开源。
