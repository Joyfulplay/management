# TimeFlow Android 1.5.1

Kotlin 和原生 Android Views，最低 Android 8.0、目标 API 35。使用系统通知、AlarmManager、UsageStatsManager 和 SQLite。无锁机功能。安装文件在[下载分支](https://github.com/Joyfulplay/management/tree/codex/downloads)，使用调试签名。

## 操作

- 在「设置」按[配对说明](../docs/LAN.md)连接 Windows 1.5.1。首次配对后应用在前台每隔约 15 秒自动检查更新。联网权限用于局域网通信。手动文件交换只作兼容和备份。
- 「概览」按日查看手机、电脑用时、专注和日记。合并时间轴标出手机前台应用、专注和休息。电脑只提供可见应用每日汇总。
- 「专注」支持暂停、延长、打断、提前结束、长短休和前台自动休息。Android 13 及以上可授权通知。系统节电可能导致非精确提醒延迟，重启设备后需重新打开应用核对计时。
- 「任务」可配置项目、轮数、每轮时长和目标软件包名。安卓以包名匹配，Windows 以进程名匹配。可以在同一个目标列表写两种名称，用逗号分隔。
- 「统计」支持 1、7、30、365 天趋势、周期变化、热力图、年度日历、打断、项目、评分和 CSV。「日记」支持多篇、自动保存、插入回顾、同步前版本另存。
- 「应用」需系统使用情况访问授权。支持显示名、自动归类、两级分类、后续生效、批量标签、排除统计和禁止归档。点应用查看年度次数、天数、时段、星期和月份。「禁止记录」只能限制本应用归档与展示，无法改变安卓自身的统计行为。
- 如需要长期明细，请在「应用」页开启本地历史归档。归档从开启时开始，前台定期归档并在下次进入时尝试补齐最近 7 天，受系统保留期限制。未开启时按需查询系统。多窗口、使用权限变化与长期未打开都可能造成统计差异。
- 设备相关设置保留在本机。没有 Windows 托盘、注册表开机启动或进程路径。分类管理支持创建、改名、调色和删除，两级名称以斜线分隔。应用私有数据会随卸载删除。

## 构建与测试

Android Studio 打开此目录，使用 JDK 17、Gradle 8.9、AGP 8.7.3、Kotlin 2.0.21 和 Android SDK 35。未包含 Gradle wrapper。使用本地签名构建的新 APK 只有签名相同才可直接覆盖旧版。

本地验证使用 PowerShell 脚本 build.ps1，调用 Kotlin 编译器、D8、AAPT2、zipalign、apksigner。脚本以仓库 out/tooling 为工具目录，需准备以下内容。

- jdk-17* 下解压 JDK 17，android-35-ext15 下放平台 android.jar，android-15 下解压 Build Tools 35.0.0。
- kotlin 下放 Kotlin compiler-embeddable、stdlib、script-runtime、daemon-embeddable 2.0.21，reflect 1.6.10，trove4j 1.0.20200330，coroutines-core-jvm 1.6.4 和 annotations 13.0。
- JVM 测试另需 org.json 20240303 保存为 json.jar。项目根目录执行 ./android/tests/verify.ps1。测试在临时库上启动 .NET 监听和 Kotlin JVM 客户端，覆盖双向传输、错误配对码、离线修改、重连去重、日记历史和软件汇总。未在安卓真机或模拟器上运行。

SDK、调试密钥、测试数据库及构建缓存均不随源码分发。

