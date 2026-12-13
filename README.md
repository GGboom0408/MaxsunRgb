# 铭瑄主板灯控 · MaxsunRgb

一个独立、轻量的 Windows 灯控小工具，用于控制 **铭瑄 B760M GAMING WIFI ACE D4**（以及同款 ENE
`VID_0CF2 / PID_7750` 控制器）主板上的 ARGB / 12V RGB 灯效，**不依赖官方 Maxsun Sync 或 TUNERGB**。

纯 C#（WinForms + WinUSB），无第三方运行时依赖，仅需 Windows 自带的 .NET Framework 4.x。
> 当前版本：**v1.0.1**（2026-12-13）· 修复「选定颜色与主板实际灯光不一致」：新增硬件色序校正。
> 首次运行会请求管理员权限（加载 WinUSB 驱动 / 打开设备需要提权）。

---

## 1. 先说调研结论

| 方案 | 是否支持你的板子 | 说明 |
|---|---|---|
| **铭瑄 MAXSUN Sync**（官方） | ✅ | 铭瑄官网「主板灯控软件」，功能齐全 |
| **TUNERGB**（第三方免费） | ✅ 明确列出 `铭瑄 B760M GAMING WIFI ACE D4` | 已装 `0.0.21`（`D:\Program Files\TUNERGB\`） |
| **OpenRGB** | ❌ 未见 MAXSUN 主板条目（有 ENE SMBus 设备支持） | 可尝试 `ENE SMBus`，不一定识别 |
| **SignalRGB + Nollie 插件** | ✅ | `Maxsun_ENE_Chip_6k7750.js`，需要装 SignalRGB |
| **本项目** | ✅ | 直接走 WinUSB 控制传输，无第三方运行时 |

协议实现参考 Nollie 开源的 SignalRGB 插件
`Maxsun_ENE_Chip_6k7750.js`（https://gitlab.com/nollie/chinese-motherboard-signalrgb-plugin），**仅用于个人硬件控制**。

## 2. 硬件情况（本机实测）

- 主板：`MAXSUN MS-B760M GAMING WIFI ACE D4`（BIOS B3.0G）
- 灯控芯片：ENE，USB 复合设备 `VID_0CF2 & PID_7750`，设备名 **MS-ARGB**
  - `MI_00` → 绑定 `winusb.inf`（程序控制用的接口）
  - `MI_01` → HID
- 已装官方驱动 `ENE_DRAM_RGB_AIO 1.0.13.0` + `PawnIO`

通道编号：`1` = ARGB 通道 1，`2` = ARGB 通道 2，`3` = 12V RGB 1，`4` = 12V RGB 2。

---

## 3. 功能特性

- **实时调色**：HSV 取色 + 通道亮度滑杆，松开即写入，无需点「应用」。
- **多通道独立控制**：软件自动探测灯带通道并显示（常见为 2 路）。
- **扫描通道**：逐个通道亮红 3 秒，快速确认哪根灯带对应哪个编号。
- **设置持久化**：颜色 / 亮度 / 模式 / 通道 / 窗口位置 / 自启状态保存到
  `%APPDATA%\MaxsunRgb\settings.ini`，下次启动自动恢复并重放灯效。
- **开机自启（可选）**：通过 Windows 计划任务 `MaxsunRgbAutostart` 以最高权限启动，
  **免每次 UAC 弹窗**，启动后自动最小化到托盘。
- **系统托盘**：关闭窗口默认最小化到托盘而不退出；双击托盘恢复，右键可「退出」。
- **动态效果**：模式「呼吸 / 彩虹」为实时动画（≤20fps），亮度滑块实时生效。
- **双形态程序**：`MaxsunRgb.exe`（图形界面）+ `MaxsunRgb-cli.exe`（命令行，方便脚本调用）。
- **硬件色序校正**：不同灯带的 RGB 通道物理排列不同（常见 `GRB`、`RBG`），若选绿色却显示蓝色，
  在界面「色序」下拉切换即可；本机实测为 `RBG`（绿、蓝互换），程序默认即 `RBG`。

## 4. 快速开始

### 图形界面

1. 双击 `MaxsunRgb.exe`，UAC 提示点「是」。
2. 程序自动连接主板灯控设备，日志区显示 `设备: 已连接`。
3. 勾选通道（可多选）→ 选颜色 → 调亮度 / 切模式，**即时生效**。
4. 不确定通道对应哪根灯带时，点「扫描通道(逐个点亮)」确认。
5. 勾选「开机自启」可设置登录后自动运行；关闭窗口默认缩到托盘。

> 若提示「未找到设备」，见第 8 节排查。

### 命令行

```text
MaxsunRgb-cli.exe --list                          # 列出设备接口路径
MaxsunRgb-cli.exe --dump                          # 打印控制器寄存器
MaxsunRgb-cli.exe --color FF0000 --channel 1 --brightness 200 --order RBG
MaxsunRgb-cli.exe --off --channel 1
MaxsunRgb-cli.exe --scan                          # 逐通道点亮 3 秒
```

## 5. 文件说明

| 文件 | 用途 |
|---|---|
| `MaxsunRgb.exe` | 主程序（图形界面，自动请求管理员权限） |
| `MaxsunRgb-cli.exe` | 命令行版（无界面），方便脚本调用 |
| `铭瑄灯控诊断.exe` | 双击（会弹 UAC）检查能否打开设备，结果弹窗并写 `diagnose.log` |
| `src/*.cs` | 源码（见第 6 节目录结构） |
| `admin.manifest` | 要求管理员权限的清单 |
| `build.cmd` | 一键编译脚本 |

## 6. 目录结构与构建

```text
maxsun-rgb/
├─ src/
│  ├─ WinUsbDevice.cs     WinUSB / SetupAPI 的 P/Invoke 封装（打开设备、控制传输）
│  ├─ LedChannel.cs       通道定义与提交寄存器表（来自官方 JS 协议）
│  ├─ LedController.cs    协议执行器：渲染灯效、写入寄存器、提交
│  ├─ MainForm.cs         主窗体：UI、托盘、设置持久化、开机自启
│  ├─ Program.cs          程序入口（GUI / 隐藏启动 / 命令行分发）
│  └─ Cli.cs              命令行子命令实现
├─ admin.manifest / build.cmd / README.md / LICENSE
```

构建（需要 .NET Framework 4.x 自带的 `csc.exe`）：

```bat
build.cmd
```

产物输出到 `build\MaxsunRgb.exe`；`build.cmd` 会自动定位 `csc.exe` 并嵌入 `admin.manifest`。
命令行版可用 `csc /target:exe /out:build\MaxsunRgb-cli.exe ... src\*.cs` 生成。

## 7. 原理（简述）

对 `MI_00` 接口用 WinUSB 发厂商控制传输：

- 读寄存器：`control_transfer(0xC0, 0x81, wValue=0, wIndex=寄存器, len)`
- 写寄存器：`control_transfer(0x40, 0x80, wValue=0, wIndex=寄存器, data)`

每个通道有：LED 数据起始地址（如 ARGB1 = `0xE300`，最多 128 灯 × RGB）、
模式 `0xE021`、速度 `0xE022`、方向 `0xE023`、亮度 `0xE029`、提交 `0xE02F`。
写一帧流程：写 LED 数据 → 写 mode=1/亮度 → 写 commit=1 → 对
`0xE021, 0xE02F, 0xE031, 0xE03F` 各写 1 做全局提交 → 停 12ms
（帧率过高会卡顿，原作者建议 ≤20fps，本程序动态效果为 20fps）。

## 8. 常见问题

- **`CreateFile 失败 (Win32 5)` 访问被拒**：没有管理员权限，或官方 TUNERGB / Maxsun Sync
  正在后台占用设备。请关闭它们并以管理员身份运行。
- **灯不亮但没报错**：先用「扫描通道」确认通道号；有的板子只有 1 个 ARGB 口。
- **选的颜色和灯带实际显示不一样**：灯带 RGB 通道排列不同。把界面「色序」依次试 `RBG` / `GRB` /
  `RGB` 等，直到红绿蓝都对上；本机为 `RBG`（选绿显示蓝、选蓝显示绿）。
- **开机自启失败**：把 `MaxsunRgb.exe` 放到固定目录（如 `C:\Tools\MaxsunRgb\`）再点一次；
  若被组策略限制计划任务，请手动添加。
- **关闭窗口后仍在后台**：默认最小化到托盘，右键托盘图标可退出。
- **想恢复原状**：打开 TUNERGB 重新应用一次即可（它会把灯效写回）。
- 修改灯效不写入 BIOS，重启后是否保留取决于主板固件；本程序不改任何持久化设置。

## 9. 更新日志

- **v1.0.1**（2026-12-13）：修复「选择的颜色与主板实际灯光不一致」——新增硬件色序校正，
  默认 `RBG`（本机实测绿、蓝通道互换）；图形界面与命令行 `--order` 均可切换
  `RGB / GRB / RBG / BGR / GBR / BRG`。
- **v1.0.0**（2026-12-13）：首次发布。

## ⚠️ 免责声明

本工具仅供个人学习与自用，通过非官方协议直接操作硬件，使用风险自负；
不当操作可能导致灯效异常，请勿用于商业分发，作者不对任何硬件损坏负责。

## 📄 许可

MIT License，详见 [LICENSE](LICENSE)。
