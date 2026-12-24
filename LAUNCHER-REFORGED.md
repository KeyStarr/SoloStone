# SoloStone Launcher · 重制版界面（Launcher Reforged）

基于开源项目 **KeyStarr/SoloStone** 官方源码（安装器 `0.8.1`，源码 revision `0ffe314546a780b715fdbe7841fa9ce1da7858e3`）改出的启动器界面重制版。
**没有修改官方核心功能与游戏内容**：安装、更新、校验、回滚、备份、卸载、启动游戏、安全策略等逻辑保持官方原样，只重做了启动器主界面与启动器侧的信息展示。

## 功能一览

| 模块 | 说明 | 主要文件 |
|---|---|---|
| 无边框自绘主界面 | 背景场景、纹章、标题字、圆形最小化/关闭；顶部及所有空白区域原生拖动窗口，四边缩放 | `Gui/LauncherForm.cs`、`Gui/LauncherSkin.cs` |
| 语言自适应 | 跟随系统语言自动中/英切换，可用 `SOLOSTONE_LANG=zh\|en` 覆盖 | `Gui/Loc.cs` |
| 官方更新动态面板 | 左侧拉取 GitHub Releases（`releases.atom`），中文/英文随语言切换 | `Gui/UpdateFeed.cs` |
| 主题库系统 | 4 套内置主题（圣殿晨曦 / 星海之约 / 凛冬要塞 / 熔渊王座），3 种布局（经典 / 镜像 / 缎带），文字效果（金色 / 霓虹 / 铬金 / 烈焰），粒子效果；支持导入/导出自制 `.sstheme` 主题包 | `Gui/Theme.cs`、`Gui/Overlays.cs` |
| 账号档案卡 | 收藏度进度环与「已拥有 / 全卡」、金币与奥术之尘、对局统计、11 职业等级、标准 / 经典 / 狂野三天梯（段位、星级、定级进度、连胜、星数加成、隐藏分、最佳段位） | `Gui/AccountData.cs` |
| 全卡总数动态统计 | 不写死数字：读取随版本下发的 `SabberStoneCore.dll` 内嵌卡牌表统计全卡（口径同游戏收藏：剔除英雄皮肤与基础英雄头像），本版本结果为 6536；按引擎文件指纹缓存到 `%LOCALAPPDATA%\SoloStone\state\card-catalog.txt`，版本更新自动重算 | `Gui/CardCatalog.cs`、`Gui/AccountData.cs` |
| 存档库 | 可视化切换存档（静默移动存档目录）、新建空白存档、复制、重命名；只操作存档库目录，不改写存档内容之外的官方逻辑 | `Gui/SaveLibrary.cs`、`Gui/Overlays.cs` |
| 已知问题修复 | 切主题后底栏「存档管理 / 主题库」按钮被误禁用的问题 | `Gui/LauncherForm.cs` |

## 相对官方源码改动的文件

```
installer/assets/launcher.ico                     启动器图标
installer/SoloStone.Launcher/SoloStone.Launcher.csproj
installer/SoloStone.Launcher/Gui/AccountData.cs   （新增）
installer/SoloStone.Launcher/Gui/CardCatalog.cs   （新增）
installer/SoloStone.Launcher/Gui/Controls.cs      （修改）
installer/SoloStone.Launcher/Gui/LauncherForm.cs  （修改）
installer/SoloStone.Launcher/Gui/LauncherModel.cs （修改）
installer/SoloStone.Launcher/Gui/LauncherSkin.cs  （新增）
installer/SoloStone.Launcher/Gui/Loc.cs           （新增）
installer/SoloStone.Launcher/Gui/Messages.cs      （修改）
installer/SoloStone.Launcher/Gui/Overlays.cs      （新增）
installer/SoloStone.Launcher/Gui/SaveLibrary.cs   （新增）
installer/SoloStone.Launcher/Gui/Texts.cs         （修改）
installer/SoloStone.Launcher/Gui/Theme.cs         （新增）
installer/SoloStone.Launcher/Gui/UpdateFeed.cs    （新增）
installer/SoloStone.Launcher/Resources/           新增美术与字体资源：
    launcher_bg.jpg / bg_anime.jpg / bg_frost.jpg / bg_ember.jpg
    crest.png / crest_anime.png / crest_frost.png / crest_ember.png
    CinzelDecorative-Bold.ttf / Marcellus-Regular.ttf
plugin/ClientBindingRows.cs、plugin/client-bindings.txt、plugin/classic-bindings.txt（照官方原样随精简仓库附带，供 csproj 链接编译）
```

其余启动器源码（`Core.cs`、`Install.cs`、`UpdateEngine.cs`、`RuntimeProtection.cs`、`WindowsHost.cs`、`WizardForm.cs` 等）与官方一致。

## 目录结构

```
installer/
  BuildInputs.targets          官方构建输入生成（公钥/仓库/序号）
  tested-client.json           官方测试过的客户端版本信息
  assets/launcher.ico
  SoloStone.Launcher/
    SoloStone.Launcher.csproj  启动器工程（net48）
    *.cs                       官方核心逻辑（未改）
    Gui/                       启动器全部界面代码（含本次重制/新增）
    Resources/                 内置背景、纹章与开源字体
plugin/                        本工程链接编译所需的官方插件绑定文件
```

## 构建

环境：Windows + .NET SDK（含 .NET Framework 4.8 参考程序集，工程通过 NuGet 包 `Microsoft.NETFramework.ReferenceAssemblies` 自动获取）。

```powershell
cd installer\SoloStone.Launcher
dotnet build SoloStone.Launcher.csproj -c Release -p:NuGetAudit=false -p:DebugType=none -p:DebugSymbols=false
```

产物：`installer\SoloStone.Launcher\bin\Release\net48\SoloStone.exe`。
如需启用官方更新签名校验，可追加官方构建脚本中的公开参数（`-p:SoloStoneRootKey=... -p:SoloStoneSigningKey=... -p:SoloStoneRepo=KeyStarr/SoloStone -p:SoloStoneSeqFloor=2`）；不传则按 `BuildInputs.targets` 的默认行为构建（更新未配置，其余功能正常）。

## 诊断用环境变量（不设置时无任何影响）

| 变量 | 作用 |
|---|---|
| `SOLOSTONE_LANG=zh\|en` | 强制界面语言 |
| `SOLOSTONE_THEME=<主题id>` | 临时指定内置主题 |
| `SOLOSTONE_OPEN_OVERLAY=themes\|saves` | 启动后直接打开主题库 / 存档管理（截图核对用） |
| `SOLOSTONE_TEST_APPLY=1` | 配合上一个变量：模拟“弹层打开时应用主题→关闭弹层”并把按钮可用状态写日志 |
| `SOLOSTONE_ENGINE_DLL=<路径>` | 指定用于统计全卡数量的 `SabberStoneCore.dll` |
| `SOLOSTONE_CARD_LOG=<路径>` | 把全卡统计结果写到指定文件 |
| `SOLOSTONE_LIBRARY_ROOT` / `SOLOSTONE_SAVES_ROOT` | 测试用的存档库 / 存档根目录覆盖 |

## 资源与许可

- 代码沿用上游仓库的许可（见 `LICENSE`、`LICENSE-ADDITIONAL-PERMISSION.md`、`NOTICE`、`NOTICE.txt`）。
- 显示字体 `Cinzel Decorative`、`Marcellus` 为 SIL Open Font License 1.1 开源字体。
- 背景图与纹章为本项目原创美术（AI 生成）资源。

## 说明

- 本仓库是**启动器源码**；启动器运行依赖的官方安装流程、游戏本体与引擎不在此精简仓库内（完整上游仓库版见另一份 zip，已把本改造覆盖进官方完整仓库结构，可直接作为 fork 推送）。
- 启动器对存档只读展示（账号数据、天梯、收藏），存档切换/新建只作用于存档库；不修改官方存档格式。