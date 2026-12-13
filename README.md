# MaxsunRgb · 铭瑄主板 RGB 灯效控制工具

一个轻量、免安装的 Windows 小工具，用于直接控制铭瑄（Maxsun）主板上 ENE 芯片的板载 RGB 灯效。
纯 C#、WinForms + WinUSB，无第三方运行时依赖（仅需 .NET Framework 4.x，Windows 自带）。

> 本工具通过 USB 直接与主板上的 ENE 灯控芯片通信，绕过厂商软件。
> 首次运行会请求管理员权限（加载 WinUSB 驱动 / 打开设备需要提权）。

---

## ✨ 功能特性

- **实时调色**：HSV 取色 + 通道亮度滑杆，松开即写入，无需点“应用”。
- **多通道独立控制**：软件会自动探测灯带通道并显示（常见为 2 路：`Channel 1` / `Channel 2`）。
- **一键关灯 / 全开**：可对所有通道统一关闭或点亮。
- **设置持久化**：上次的颜色、亮度、窗口位置、开机自启状态自动保存到
  `%APPDATA%\MaxsunRgb\settings.ini`，下次启动自动恢复并重放灯效。
- **开机自启（可选）**：通过 Windows 计划任务以最高权限启动，**免每次 UAC 弹窗**，启动后自动最小化到托盘。
- **系统托盘**：关闭窗口默认最小化到托盘而不退出；托盘菜单可显示主界面或退出。
- **命令行模式**：支持脚本化调用（见下文）。

---

## 🚀 快速开始

1. 双击 `MaxsunRgb.exe`（或在 `build\` 目录下运行），在 UAC 提示中点“是”。
2. 程序会自动连接主板灯控设备，界面顶部显示 `设备: 已连接`。
3. 拖动亮度滑杆或点击色板选择颜色，灯效即时生效。
4. 勾选“开机自启”可设置登录后自动运行。

> 若提示“未找到设备”，请确认主板型号带 ENE 灯控芯片、且未被厂商灯效软件独占占用。

### 命令行参数

```text
MaxsunRgb.exe                      启动图形界面
MaxsunRgb.exe --list               列出设备接口路径
MaxsunRgb.exe --dump               打印当前寄存器
MaxsunRgb.exe --color FF0000 --channel 1 --brightness 200
MaxsunRgb.exe --off --channel 1
MaxsunRgb.exe --scan               逐个通道点亮 3 秒
```

---

## 🛠 从源码构建

需要 .NET Framework 4.x 的 `csc.exe`（Windows 自带，路径通常为
`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）。

```bat
build.cmd
```

产物输出到 `build\MaxsunRgb.exe`。`build.cmd` 会自动定位 `csc.exe` 并嵌入
`admin.manifest`（请求管理员权限）。

---

## 📁 目录结构

```text
maxsun-rgb/
├─ src/
│  ├─ WinUsbDevice.cs     WinUSB / SetupAPI 的 P/Invoke 封装（打开设备、控制传输）
│  ├─ LedChannel.cs       通道定义与提交寄存器表（来自官方 JS 协议）
│  ├─ LedController.cs    协议执行器：渲染灯效、写入寄存器、提交
│  ├─ MainForm.cs         主窗体：UI、托盘、设置持久化、开机自启
│  ├─ Program.cs          程序入口（GUI / 隐藏启动 / 命令行分发）
│  └─ Cli.cs              命令行子命令实现
├─ admin.manifest         请求管理员权限的应用清单
├─ build.cmd              一键编译脚本
└─ README.md
```

---

## 🔬 工作原理（简要）

1. 通过 SetupAPI 枚举 USB 设备，匹配 ENE 灯控芯片接口（VID `0x0CF2`，接口 GUID
   `{a5dc...}`），用 `WinUsb_Initialize` 打开（需 `FILE_FLAG_OVERLAPPED`）。
2. 通过 `WinUsb_ControlTransfer` 读写芯片的寄存器窗口（`0x4000` 起）。
3. 渲染顺序：配置 → 写每颗灯的 RGB → 写模式/速度/方向/亮度 → 提交寄存器
   (`0xE021/0xE02F/0xE031/0xE03F`) 写入 `1` 生效。
4. 亮度寄存器固定写 `0x00`（芯片以全局亮度为基准，无需额外设置）。

> 协议细节参考自公开的社区项目（Nollie / OpenRGB ENE 驱动思路），仅用于个人硬件控制。

---

## ❓ 常见问题

| 现象 | 排查 |
| --- | --- |
| 未找到设备 | 确认是 ENE 芯片主板；关闭官方灯效软件；确认以管理员运行 |
| 灯效不变化 | 检查是否写入成功；部分通道需先 `--scan` 点亮确认编号 |
| 开机自启失败 | 查看日志；计划任务需管理员权限创建，若被组策略限制请手动添加 |
| 关闭窗口后仍在后台 | 默认最小化到托盘，右键托盘图标可退出 |

---

## ⚠️ 免责声明

本工具仅供个人学习与自用，通过非官方协议直接操作硬件。使用风险自负：
不当操作可能导致灯效异常，请勿用于商业分发。作者不对任何硬件损坏负责。

## 📄 许可

MIT License，详见 [LICENSE](LICENSE)。
