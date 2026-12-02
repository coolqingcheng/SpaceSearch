# SpaceSearch

Windows 上的 **原生编译、极低内存占用** macOS Spotlight 风格快速启动与全盘文件搜索工具。不同于基于 Electron / Chromium / WebView 的桌面启动器，SpaceSearch 采用 **C# / .NET 10 NativeAOT** 直接编译为原生机器码，常驻后台几乎零负担、按 `Alt + Space` 毫秒级即刻响应，同时支持检索传统桌面应用、Microsoft Store / MSIX 应用（如 ChatGPT、终端、计算器等）以及通过 [Everything](https://www.voidtools.com/) 检索全盘本地文件。

* **真正原生，非 Electron**：基于 C# / .NET 10 NativeAOT + [Avalonia](https://avaloniaui.net/) 12 编译为原生可执行文件，不捆绑 Chromium 内核与 Node.js 运行时，**超低内存占用、瞬时冷启动、安装包仅 ~13 MB**
* **免运行时依赖**：单目录自包含原生程序，免安装 .NET 运行时，支持免管理员权限安装
* **中文友好**：全拼、拼音首字母简写、多音字与中英文混合模糊匹配
* **精致视觉**：扁平暖橙图标、内置 6 套深/浅主题实时预览切换、窗口自由拖拽
* **自动更新**：内置基于 GitHub Releases 的安全自动更新（支持 SHA-256 校验与免 UAC 静默升级）
* **开源协议**：[MIT License](LICENSE)

---

## 核心功能

### 悬浮搜索框
* 全局快捷键唤起/隐藏（默认 `Alt + Space`，可在设置中任意录制修改与测试）
* 支持失焦自动隐藏、`Esc` 隐藏，支持拖拽窗口定位（双击顶部手柄条一键居中）
* `↑` / `↓` 循环选择，`Enter` 或鼠标单击打开，匹配字符高亮显示
* 「常用」与「最近使用」支持单条悬停移除、分组原位确认清空及 6 秒限时撤销

### 应用程序检索
* 同时扫描注册表、开始菜单 `.lnk` 快捷方式及 Windows `shell:AppsFolder`（完整覆盖 Microsoft Store / MSIX / UWP 应用）
* 支持模糊匹配（`wxb` 命中 `微信`）、全拼（`weixin`）、首字母（`wx`）及多音字（`音乐` → `yinle` / `yinyue`）
* 原生提取 32 位高清透明通道图标

### 本地文件检索（Everything 集成）
* 通过官方 Everything SDK 调用正在运行的 Everything 实例实现全盘毫秒级检索
* 后台维护中文目录拼音索引（缓存在 `%LOCALAPPDATA%\SpaceSearch\fileindex.bin`）
* 未运行 Everything 时，底部状态胶囊与无结果空态提供 **一键静默启动 Everything** 并自动刷新搜索结果

### 主题与自动更新
* 内置 6 套主题（**熔岩暖橙·深** / **晨曦暖橙·浅** / **深海湛蓝·深** / **晴空浅蓝·浅** / **翠影森绿·深** / **星云幻紫·深**），设置页支持缩略图卡片点击实时预览
* 启动时后台静默检测 GitHub Releases 新版本（每 24 小时最多一次），有更新时在搜索框设置图标显示轻提醒；在设置页或托盘菜单可随时一键检查、显示进度条下载、SHA-256 校验并静默完成升级与重启

---

## 安装与更新

前往 [GitHub Releases](https://github.com/coolqingcheng/SpaceSearch/releases) 下载最新版 `SpaceSearch-x.y.z-setup.exe`：

* 免管理员权限，默认安装到 `%LOCALAPPDATA%\Programs\SpaceSearch`
* 中英文双语安装向导，支持可选开机自启（`--background` 静默驻留托盘）
* 后续版本发布后，可在应用内「设置 → 软件更新」一键自动升级

配置文件位于 `%APPDATA%\SpaceSearch\settings.txt`，错误日志位于 `%LOCALAPPDATA%\SpaceSearch\error.log`。

---

## 开发与发布

```powershell
# 编译
dotnet build SpaceSearch.sln

# 运行单元测试
dotnet test tests\SpaceSearch.Core.Tests

# 本地运行
dotnet run --project src\SpaceSearch.App

# 本地 NativeAOT 发布并打包安装包（需安装 Inno Setup 6）
pwsh installer\build.ps1
```

### 发布新版本（GitHub Actions 自动构建）

1. 更新 [Directory.Build.props](Directory.Build.props) 中的 `<Version>`
2. 打标签并推送，GitHub Actions（`.github/workflows/release.yml`）会自动跑单测、编译 NativeAOT + Inno Setup 安装包、生成 `SHA256SUMS.txt` 并发布 Release：

```powershell
git tag v1.0.1
git push origin main --tags
```

推送完成后，已安装旧版本 SpaceSearch 的用户会自动检测到新版本并可一键更新。

---

## 目录结构

```
src/SpaceSearch.Core         搜索核心、拼音、Everything SDK、热键与自动更新（与 UI 无关）
  Apps/AppCatalog.cs         Win32 + MSIX/Store (shell:AppsFolder) 应用扫描
  Everything/                Everything SDK 封装与自动启动器
  Hotkey/                    全局快捷键注册与消息循环
  Icons/IconExtractor.cs     Win32 & MSIX 高清图标提取
  Pinyin/                    拼音表与中文目录拼音索引
  Recent/                    常用计数、最近文件与撤销快照
  Search/                    模糊匹配、打分、启动器与结果组装
  Startup/StartupManager.cs  开机自启注册表管理
  Updates/UpdateService.cs   GitHub Releases 自动更新与 SHA-256 校验
src/SpaceSearch.App          Avalonia 12 界面与多主题系统
tools/IconGen                扁平风多尺寸 .ico 与 PNG 图标生成器
tools/PinyinTableGen         从 Unicode Unihan 数据生成拼音表
installer/                   Inno Setup 6 安装包脚本
tests/                       xUnit 单元测试
.github/workflows/           CI 测试与 Release 自动打包发布工作流
```

---

## 致谢与许可

* 本项目采用 **[MIT License](LICENSE)** 开源。
* **拼音数据**：来自 [Unicode Unihan 数据库](https://www.unicode.org/charts/unihan.html)，由 `tools/PinyinTableGen` 预处理为 `pinyin.bin`。
* **Everything SDK**：[voidtools/Everything-SDK](https://github.com/voidtools/Everything-SDK)（MIT 许可），`src/SpaceSearch.Core/Resources/Everything64.dll` 为官方 1.4 版二进制；Everything 本体需用户单独安装。
