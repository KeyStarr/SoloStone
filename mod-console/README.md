# SoloStone Mod Console

一个自绘 WinForms 的 SoloStone「插件安装 / 校验 / 回滚 + 启动」控制台，作为上游 `installer/` 之外的另一种图形前端。
A self-drawn WinForms console for installing, verifying, rolling back and launching the SoloStone plugin.

界面语言跟随系统 UI（中文 / 英文），不写注册表、不在 C 盘产生文件。

## 源码许可

本目录下的启动器源码按 **AGPL-3.0-or-later** 发布，与仓库根目录的 `LICENSE` 一致。
启动器运行时展示的《使用协议》与“付费即被骗”提示属于项目的防诈骗文案，不改变 AGPL 授予你的权利。

## 文件

| 文件 | 作用 |
| --- | --- |
| `Core.cs` | 安装 / 校验 / 回滚引擎，逐文件 SHA-256、备份与自动回滚；`SavesArchive` 存档快照与 `Diagnostics` 诊断包 |
| `Ui.cs` | 自绘主界面、回滚窗、存档中心、防诈骗提示窗 |
| `License.cs` | 协议 / 提示的解密验签、签署令牌、协议窗 |
| `Secret.cs` | 两个密钥种子的 XOR-HEX 存放与运行时解码 |
| `Seal.cs` | 发布构建的完整性自校验（资源哈希 + 自身 exe HMAC 槽位） |
| `Lang.cs` | 中英界面文案，跟随系统 UI 语言，支持 `--lang=zh` / `--lang=en` |
| `Program.cs` | 入口：DPI、单实例、协议闸门、启动界面 |
| `TestCli.cs` / `CliMain.cs` | 安装 / 校验 / 回滚的命令行自检入口 |
| `LicenseTestMain.cs` | 协议解密测试入口（不参与主程序编译） |

## 构建

要求：Windows 10/11 x64、.NET Framework 4.8、任意 .NET SDK 的 Roslyn `csc.dll`（改 `build.ps1` 顶部路径即可）。

**本目录不包含 `payload.zip` 与 `*.bin`**：它们要么来自你自己的客户端，要么由脚本在本地生成，按仓库规则不入库。

```powershell
# 1) 生成加密协议与提示（写入 license.bin / license.en.bin / notice.bin / notice.en.bin）
powershell -File .\build-license.ps1
powershell -File .\build-notice.ps1

# 2) 从你自己的客户端采集 35 个插件文件，生成 payload.zip
powershell -File .\build-payload.ps1 -Root "D:\path\to\Hearthstone"

# 3) 编译（输出到本目录的上级，即仓库根目录，已被根 .gitignore 忽略）
powershell -File .\build.ps1
```

产物：`..\SoloStone Mod 控制台.exe`。

图标默认复用 `installer/assets/launcher.ico`；如果把自定义 `app.ico` 放进本目录，`build.ps1` 会优先使用它（该文件已被 `.gitignore` 忽略）。

## 完整性自校验

- **发布构建**（`build.ps1` 传 `/define:SEAL_RELEASE`）启动时校验 5 个内嵌资源（`payload.zip`、中英协议、中英提示）的 SHA-256，并按魔数 `SSELFSEAL/1` 定位 exe 内的 32 字节槽位，用 HMAC-SHA256 比对整份文件；任一不符即弹窗退出。
- **源码构建**（自己用 csc 编译、未带该宏）会跳过上述校验（`Seal.Enforced = false`），方便二次开发；这是刻意设计，开源代码包可以自由修改、编译、直接运行。
- 这只是抬高改包成本，不是不可破：源码与密钥种子都在这里，任何人都能重算。

## 其它

- 不写注册表、不写 C 盘；备份、存档快照、诊断包都落在客户端目录。
- 安装只覆盖插件文件，不动 `saves/` 与游戏本体。
- 构建脚本把所有临时文件指向本目录 `.tmp/`（已在 `.gitignore` 中）。
