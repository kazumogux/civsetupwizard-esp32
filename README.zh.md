# CivSetupWizard - ESP32

[English](README.md) | [日本語](README.ja.md) | [Español](README.es.md) | 中文 | [Português](README.pt.md) | [한국어](README.ko.md)

**版本 v1.1.1**

CivSetupWizard - ESP32 是一个 Windows 设置向导，用于在 Switch 2（FW
23.0.1）上通过 Civ VII 安装 kaiHEN。需要 ESP32-S3 开发板和 microSD 卡。
这不是只靠 PC 就能完成的工具。

> ESP32 会加入 Civ VII 的无线大厅并安装 autoloader 存档。

它带你完成：通过 COM 把 Civ-Autoloader 写入 ESP32-S3 N16R8、主机
设置、SD 卡准备、安装 autoloader 存档（ESP32 加入 Civ VII 无线大厅，无需
键盘输入，因此 JIS/US 布局和日本国内限定机型都不影响）、安装自制软件
（.nro），以及可选的 exFAT 激活。

- 操作系统：Windows 10 / 11（64 位）
- 界面语言：**日本語 / English / Español / 中文 / Português / 한국어**（按 Windows 显示语言自动
  检测，可在应用内切换）

## 截图

<img src="docs/screenshots/zh-1.png" alt="1 注意事项" width="49%"> <img src="docs/screenshots/zh-3.png" alt="3 烧录" width="49%">

<img src="docs/screenshots/zh-5.png" alt="5 SD 卡" width="49%"> <img src="docs/screenshots/zh-10.png" alt="10 Express" width="49%">

## ⚠️ 请先阅读

- **仅支持 Nintendo Switch 2 系统版本 23.0.1**，其他版本无法使用。
- 改机可能违反任天堂的使用条款，**主机或账号可能被 BAN（封禁）**。
- 作业中和作业后都**不要让 Switch 联网**（包括 eShop、在线游戏和系统更新）。
- **一切后果自负**，作者不对损坏或数据丢失负责。
- 本工具**不自制 exploit 或 payload**。它写入官方
  [SeanHeuc/Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader) ESP32
  包。第一页的版本列表从 GitHub 按最新顺序获取，并始终自动选择最新组合
  （可以只在本次手动更改，但不会保存，下次启动仍会回到最新组合）。
  第一页还会显示上次安装的版本。下载会用 GitHub API 的 SHA-256 digest 和
  zip 内的 `SHA256SUMS` 验证。
  固件不随工具打包（其 ESP32 LDN 传输部分为 GPL-3.0-only/AGPL-3.0，许可证
  文本在 `third_party/Civ-Autoloader/`）。也可以手动选择软件包。
- 「安装」页会**覆盖当前用户的 Civ VII 存档**，且没有自动备份。请使用没有
  进度的其他用户。删除存档即可恢复主机状态，也可以反复重新安装。
- **kaiHEN 不随工具打包**，但向导会下载你选择的版本（官方 ouncebrew 与
  SeanHeuc/kaihen fork 的版本按最新顺序混合显示；用 GitHub API 的 SHA-256
  digest 验证）并安装到可移动 SD 卡。已有的 `kaihen/` 文件夹会
  带时间戳移开；系统/网络驱动器会被阻止。「SD 准备」页可经明确确认后格式化
  FAT32（会清空整张卡）。
- **prod.keys 必须是你自己的**（从你的 Switch 1 提取）。只读取 LDN 所需的
  4 把密钥并写入 ESP32 的 keys 分区；密钥值不会出现在画面、日志或文件中，
  但会**以明文保存在 ESP32 内**。转交开发板前请完整擦除。
- 没有盗版、游戏备份、NAND 转储或票据相关功能。
- exFAT 安装器不随工具打包、再分发，也不会自动下载。请自行下载
  [AIO NX2 Local Updater v1.0.1](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  的 GBAtemp 附件并解压，然后在向导中从该文件夹把
  `SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro` 作为文件选中。本工具不会
  打包、下载或解密任天堂固件和 prod.keys。
- **已在实机验证（2026-12-09/10，开发者的 Switch 2 / 23.0.1）**：ESP32
  写入、SD 准备（包括 FAT32 格式化）、存档安装、kaiHEN 启动（FS 竞争失败
  4 次 → 重启主机 → 第 5 次成功；Civ-Autoloader 是 beta 版，成功率较低），
  以及通过 SD 路径激活 exFAT。

## 需要准备的东西（按用途）

没有标注「自动下载」的都需要你自己准备。prod.keys 和 Switch 1/2 固件不会
打包或自动下载。

**1. ESP32 写入用（「写入」页）**

- Windows PC（自备）
- ESP32-S3 **N16R8** 开发板（16MB flash / 8MB OPI PSRAM）和数据 USB 线（自备）
- prod.keys（自备，从你的 Switch 1 提取；exFAT 也用同一个）
- 官方 Civ-Autoloader ESP32 包 zip（自动下载，或手动选择）

**2. SD / kaiHEN 安装用（「SD 准备」「安装」页）**

- 系统版本 23.0.1 的 Switch 2（自备）
- Civ VII 卡带（Switch 1 版、实体 1.0.0）（自备）
- microSD 卡（自备；exFAT 未激活时用普通 FAT32 microSD）
- kaiHEN（自动下载；在「SD 准备」页安装到 SD 卡）

**3. exFAT 激活用（可选；在「exFAT 文件」页放置，在「exFAT」页执行）**

- AIO NX2 Local Updater v1.0.1 内的 `nx2-exfat-installer.nro`
  （自己准备：从已下载的 AIO 文件夹选择；不打包/再分发/自动下载）
- prod.keys（自备，同上）
- Switch 1 固件转储 `nx1_fw/`（自备；不打包或自动下载）
- Switch 2 固件 23.0.1 `firmwares/NX2_23_0_1/`（自备，文件形式；
  不打包或自动下载）
- microSD Express 卡（自备）

| 下载 | 文件 | 需要 |
| --- | --- | --- |
| 轻量版 | `CivSetupWizard-ESP32-v1.1.1-win-x64.zip`（约 0.6 MB） | .NET 8 Desktop Runtime |
| 自包含版 | `CivSetupWizard-ESP32-v1.1.1-win-x64-self-contained.zip`（约 63 MB） | 无 |

两个 zip 都包含 `third_party/Civ-Autoloader/`（许可证和第三方声明），都不
包含固件或 kaiHEN。

## 使用方法

解压后运行 `CivSetupWizard.exe`。先在第 1 页选择课程——完整安装，或仅
Express 重新放置——并指定适用的选项（ESP32 已刷写、是否启用 exFAT、SD
卡或 FTP 路径）。之后向导只显示该课程需要的页面：共 3–10 步，屏幕上的
编号按课程编排，没有空的过渡页。有要求的页面会在顶部固定显示还缺少
什么。全部页面按可能出现的顺序如下：

1. **注意事项（课程选择）** — 工具说明和警告；勾选同意后继续。完整安装时，
   本页还选择课程选项：ESP32 已刷写（跳过「写入」页）、是否启用 exFAT、
   放置路径——SD 卡或 FTP（在折叠的详细区内）。如果已经安装好、只想把
   kaiHEN 重新放到 Express 卡上，勾选同意后启用的「已安装——只把 kaiHEN
   重新放到 Express 卡」，点下一步会直接跳到 Express 页。
2. **准备** — 按用途分组列出需要准备的东西（见上）。
3. **写入** — 选择 COM 端口（自动检测）、官方包（自动下载或手动）和
   prod.keys。清单会显示缺少的项目。写入会擦除使用范围、写入镜像和密钥
   blob 并验证 MD5。已写入的开发板可跳过此步。
4. **主机设置** — 关闭自动更新、关闭错误信息发送，以及 90DNS（仅当主机有
   Wi-Fi 连接设置时才需要；一个都没有则无需设置 DNS）。包含 ESP32 的
   N-Hole 离线接入点说明。
5. **SD 准备** — 下载 kaiHEN 并安装到 SD 卡（可经明确确认后格式化
   FAT32）。自制软件和 exFAT 文件的放置方式按第 1 页所选路径：
   **SD 卡路径**（默认，推荐：在选择对话框（搜索/分类筛选/全选）中选中
   的软件在这里与 kaiHEN 一起放置，exFAT 文件在下一页「exFAT 文件」
   放置）或 **FTP 路径**（在「应用」「exFAT」页发送；需要主机和 PC 都
   连到 N-Hole AP，或家庭 LAN + 90DNS）。
6. **exFAT文件（可选）** — SD 路径：在顶部选择**「启用 exFAT」**，把 exFAT
   安装器及其附带文件/文件夹（`prod.keys` / `nx1_fw/` /
   `firmwares/NX2_23_0_1/`）放到 SD 卡上。每项都是标签 + 路径 +
   **浏览…** 一行（安装器从已下载的 AIO 文件夹手动选择，绝不自动下载）。
   页面会直接检查卡上的实际内容，放置前后都逐项显示 **○**（已有）/
   **×**（没有）；只选中文件并不会放置，要按放置按钮。选择「不启用／主机已启用 exFAT」会让本页变灰，不放置即可继续（已启用的
   主机可在 Express 页重新放置；在「SD 准备」页选的驱动器会带到本页）。
   FTP 路径：顶部两个选项相同，这里只有说明，选择和发送在「exFAT」页。
7. **安装** — 插入准备好的 SD 卡（普通 microSD 会显示「只能使用 microSD
   Express」的警告，这不是故障：按 HOME 关闭，不要在主机里格式化）。保持
   主机离线（Wi-Fi 射频开着，但不要连接家里 Wi-Fi），打开 Civ VII →
   多人游戏 → 无线 → 创建游戏 → 托管大厅。离线时 Civ VII 本身会非常慢，
   这是正常的。确认手机/PC 的 Wi-Fi 列表里有「N-Hole」（没有就重插 USB 或
   按 RST），然后按一次 ESP32 的 BOOT 按钮。主机显示 `Install finished`
   后，完全关闭 Civ VII，重启并选择「加载游戏」启动 kaiHEN。红色的
   `Failed` / `STATE IS SAFE TO RESTART` 画面不是故障：完全关闭 Civ VII、
   重启、再次加载游戏即可（可能要试几次；重启主机也有效）。SD 路径下
   `Install finished` 后可拔掉 ESP32；FTP/N-Hole 路径下发送完成前保持供电。
8. **应用**（仅 FTP 路径）— 从列表选择软件（打开「SD 准备」或
   「Express」页时自动刷新；这里只能手动刷新；列表只用 PC 的网络，不
   需要 Switch IP），通过 ounceshell 的 FTP 发送到 `sdcard/switch`
   （IP 手动输入）。SD 路径下不显示本页，软件在「SD 准备」页放置。
9. **exFAT（可选）** — SD 路径：显示已放置内容和主机侧步骤。FTP 路径：
   把安装器和附带文件一起发送。主机侧：开启飞行模式，从 hbmenu 启动
   nx2-exfat-installer，然后按以下顺序选择：
   1. 在 **Available actions** 中按 **[A] Install exFAT / Firmware from SD
      (100% offline)**（不要选 [X] LAN）。
   2. 出现 **"Transfer OK! Apply now via the official updater?"** 时按
      **[A] Confirm**（不要选 [B] Cancel）。
   3. 看到 **"SUCCESS! BootImagePackageExFat flashed... Reboot Switch 2 to
      enable exFAT!"** 后按 **[+] Exit** 并重启主机。回到菜单后不要再按
      [A]（会出现红色 `Receive failed` 错误，容易混淆）。
   重启后离线确认 microSD Express 能被识别。
   **注意**：启用 exFAT 后切换到 microSD Express 卡时，请把安装用的 microSD 的全部内容
   （`kaihen/`、`switch/`、`hbmenu.nro` 等所有文件）复制到 Express 卡；如果卡是空的，
   kaiHEN 将无法启动。另外，Civ VII 从启动到菜单可以操作可能需要一些时间，这是正常的，
   开启飞行模式可以稍微快一点。
10. **Express（可选）** — 启用 exFAT 后，只把 kaiHEN 一套和所选软件重新放置到 microSD Express 卡（exFAT，不格式化），并用 ○/× 确认卡上内容。软件用与「SD 准备」页相同的选择对话框选择（相同的列表和选择，打开时自动刷新），选中的软件会在同一次重新放置中一起放入。Express 卡为空时无法启动 kaiHEN；手动复制安装用 microSD 的全部内容也可以。
11. **完成** — 今后的启动方法（Civ VII → 加载游戏 → kaiHEN → 在游戏上按住
   R 打开 hbmenu；删除存档即可恢复）。

### 语言和设置

- 界面语言按 Windows 自动检测（日语/西班牙语/中文/葡萄牙语/韩语，否则英语），
  可在顶栏的语言下拉菜单切换。
- 设置和缓存位于 `%APPDATA%\CivSetupWizard\`（`settings.json` — 语言、
  仅 prod.keys 路径、放置路径；`cache\` — 下载的软件包）。删除它们不影响
  主机或已写入的开发板。

## 构建

```bash
dotnet build src/CivSetupWizard/CivSetupWizard.csproj -c Release
dotnet run --project tests/CivSetup.Core.Tests/CivSetup.Core.Tests.csproj -c Release
```

## 鸣谢

- [Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader)（SeanHeuc）—
  ESP32 安装器和 autoloader 存档。许可证声明在 `third_party/Civ-Autoloader/`。
- kaiHEN（SeanHeuc fork）— 主机侧 HEN。
- [AIO NX2 Local Updater](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  （JmpCallPoo）— exFAT 安装器（nx2-exfat-installer.nro）的来源。
- CivSwitch / CivSwitchFS（Gezine）— 本工具所基于的原始机制。

## 许可证

GPL-2.0。见 [LICENSE](LICENSE)。

本工具不是上述任何项目的官方工具。

## 免责声明

本工具是教育/研究目的的辅助工具。作者不对使用造成的任何损害负责。无意
侵犯任天堂或任何权利人的商标与著作权，也不包含获取或分发游戏副本的功能。
