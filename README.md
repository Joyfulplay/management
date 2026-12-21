# TimeFlow · Windows 与 Android

[下载安装包和校验值](https://github.com/Joyfulplay/management/tree/codex/downloads) · [首次配对与自动同步](docs/LAN.md) · [版本目录](versions/README.md) · [原生安卓工程](android/)

当前版本为 **1.5.2**，详见[澎湃 OS 适配及跨端说明](docs/HyperOS-1.5.2.md)。Windows 代码位于 [versions/1.5](versions/1.5/)，安卓使用 Kotlin 和 Android Views。两端首次配对后在同一局域网自动同步。无需服务器，不锁机。安卓为调试签名预览版。

| 工程 | 功能 |
| --- | --- |
| [1.2](versions/1.2/) | 原始 Windows 版本快照。仓库根目录的 windows 同样保留旧基线 |
| [1.3](versions/1.3/) | 番茄循环、暂停与打断、长短休、基础报表 |
| [1.4](versions/1.4/) | 任务、目标、热力图和软件交叉统计 |
| [1.5](versions/1.5/) | 日记回顾、评分、年度日历、导出、本地网络自动同步 |
| [Android](android/) | 原生移动端、应用归类和用时分析、历史归档、跨端同步 |

Windows 升级前请从托盘退出 TimeFlow，直接运行新版安装包，无需先卸载。安装程序按 1.5、1.4、1.3、1.2 的顺序选择一个已安装版本，复用它的目录和卸载项。其他独立安装保留。1.5 系列继续使用原有个人记录，1.2–1.4 的数据保留在原目录，不会自动迁移或合并。

### 构建和测试

Windows 使用 .NET 10、Windows SDK 和 Inno Setup 7。在仓库目录运行 `./versions/build.ps1 1.5`。安卓可用 Android Studio 打开 android 目录。跨端测试脚本和本机工具要求见 [Android 说明](android/README.md)。配对码、个人数据、私钥、SDK 和中间产物不包含在源码分支中。

---

## 旧版 1.2 使用和构建说明

## 安装版

运行 [TimeFlow 1.2 安装包](https://github.com/Joyfulplay/management/tree/codex/downloads)，在“准备安装”页点击“安装”后继续。安装到当前用户的 `%LOCALAPPDATA%\Programs\TimeFlow`，创建桌面和开始菜单快捷方式，完成后启动。覆盖安装前请从托盘退出。可通过 Windows 已安装的应用卸载，个人数据保留。

重新构建安装包需要 Inno Setup 7。以下命令假定便携编译器位于 `out\Inno`，使用干净的发布目录。

```powershell
dotnet publish windows/TimeFlow -c Release -p:Platform=x64 -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true -o out/InstallFiles
.\out\Inno\ISCC.exe windows\Installer\TimeFlow.iss
```

## 免安装预览版

在本机运行 [TimeFlow.exe](out/TimeFlow/TimeFlow.exe)。保留同目录依赖。使用 Windows 11 x64、.NET 10 和 Windows App Runtime 2.7.2，未打包 MSIX。

点击左下「预览示例数据」试用。示例库只在内存里，退出即丢弃。实际使用前请先退出示例。运行期间只打开一个实例。

## 使用和数据

### 使用统计（1.2）

- 在左侧「使用统计」选择软件和年份。首次进入默认展示今年累计时长最多的软件。可查看使用次数、累计时长、使用天数、平均每次时长和最近使用时间。点击「刷新」读取最新记录。
- 一次连续前台使用计一次，切换到其他软件再返回会重新计次。跨午夜的同一次使用在所选年内只计一次，跨年时每年各计一次，时长按实际落入各年的部分统计。常用时段、星期和月份的图表均按使用时长计算，悬停月柱可查看具体时长。
- 统计只覆盖本机已采集的记录，排除「排除统计」和「禁止记录」的软件。无法还原未开启记录时的使用情况、进程启动次数或具体操作内容。

### 软件归类（1.1）

- 打开「归类 → 软件管理」。按进程名识别应用，读取已有记录并自动匹配常用软件。可关闭自动归类，手动选择始终优先。同名进程共享一份设置。能读取程序文件时，会在本机保存其路径以显示图标。旧记录重新采样后才能补全路径。不会读取窗口标题、网页地址或文档内容。
- 点击某行的分类可快速调整全部历史和未来记录。点击「编辑」可仅对今后的分类生效、修改显示名称、输入逗号分隔的标签或选择记录策略。勾选多行可批量设置分类、增删或替换标签。全选包含当前筛选下尚未展开的行。
- 「分类管理」可新建、改名、调色或删除两级分类。删除前先处理子分类，删除后关联记录回到未分类。原始时段不改写。概览可在应用与一级分类间切换，时间轴显示具体分类。一个时段只计一次，多标签不增加时长。
- 软件列表保留全部已发现应用，时间范围只影响时长、次数、最近使用和时间归类率。归类率按正常记录中有分类的秒数占比计算。点击「刷新」获取最新采样。
- 「排除统计」仍采样，「禁止记录」停止后续采样。两者都从概览、时间轴和归类率中排除，软件管理仍能查看已有时长。恢复正常可重新纳入统计。旧版客户端不支持这些策略。软件档案和归类配置仅留在本机。

### 记录与存储

- 概览可切换日期。首次使用手动开启记录，后续启动沿用开关。每 5 秒采样一次前台进程名，切换时长有采样误差，超过 3 分钟无输入后暂停。时间轴展示最近 100 条，分布按整天计算。
- 默认关闭窗口后驻留 Windows 托盘，记录和专注计时继续运行。单击托盘图标或再次运行程序即可唤回。右键菜单可切换记录、打开设置或退出。彻底退出后停止采集和提醒。专注按结束时间恢复，下次启动补记到期时段。当前提醒只在应用内显示。
- 在「设置 → 启动与关闭」可关闭托盘驻留，或开启默认关闭的开机启动。开启后当前用户登录 Windows 时以 `--tray` 静默启动。移动程序前请关闭开机启动，在新位置重新开启。示例模式不可修改这两项设置。
- 日记按日多篇，停笔约 1 秒、切换页面和正常退出时保存。数据库在 `%LOCALAPPDATA%\TimeFlow\timeflow.db`，未加密。备份前退出应用并复制整个数据目录。当前无云端备份。
- 预览示例期间真实库不会采集，正式专注的截止时间仍按实际时间计算。

## 代码和验证

- `windows/TimeFlow` 为 WinUI 3 桌面项目。MainWindow 管理导航与日期，ActivityView、JournalView、FocusView 分别提供模块界面。ActivityTracker 目前在 UI 进程内运行，独立原生后台采集器留待后续。
- `windows/Core` 是独立 .NET 类库。Modules 定义日记、时段、专注模型。Storage 按模块、ID 存储 JSON 记录，使用日期索引。新增模块可使用独立模块名和类型，不依赖 UI。
- 同步接口 ISyncProvider 提供推送及按游标拉取的扩展点。业务记录写入时同时设置 pending，按设备、模块、ID 和修订号识别变更。每批最多 100 条，确认成功时只清除对应修订，失败保留。设备开关与运行中的计时器不入队。尚未实现 WebDAV、加密传输、拉取落库、冲突合并或历史版本。不要把活动中的 SQLite 文件放进同步盘。
- `windows/Checks` 使用独立临时库、模拟传输验证持久化、专注恢复、跨日、失败重试与并发编辑。

在根目录使用 PowerShell 执行以下命令。重新发布前从托盘右键菜单或设置页退出已打开的发布版。

```powershell
dotnet run --project windows/Checks -c Release
dotnet build windows/TimeFlow -c Release -p:Platform=x64 -r win-x64
dotnet publish windows/TimeFlow -c Release -p:Platform=x64 -r win-x64 --self-contained false -o out/TimeFlow
```
