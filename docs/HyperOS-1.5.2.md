# TimeFlow 1.5.2 · 澎湃 OS 与 Windows 联动

## 手机设置

1. 用本机同一密钥签名的 1.5.2 APK 覆盖安装。不要先卸载。打开「设置 → 澎湃 OS 与安卓系统」查看机型、系统版本、通知、精确提醒及局域网授权状态。
2. 在「使用情况」授予 TimeFlow 访问权限。进入「应用」或「概览」选择日期。交互亮屏统计从系统进入可交互状态算到退出、关机或当日结束，包含部分锁屏交互。锁屏隐藏事件不等于密码或生物识别成功次数。某天没有事件时显示不可计算。系统可用事件有保留期限。
3. 「任务 → 加入今天」将待办放入「我的一天」。日期改变后旧任务仍保留在全部任务中。电脑和手机使用各自的本地日期。
4. 在支持标准安卓小部件的启动器中长按桌面，选择 TimeFlow「我的一天」4×2。显示已结算的专注分钟、待办数和当前计时状态，点按返回应用。桌面可见性由系统和启动器控制，未提交小米小部件商店审核。
5. 计时通知使用系统倒计时，支持的设备会请求实时更新样式。系统可以降级显示普通通知。可按需允许精确闹钟，无权限时仍安排普通到期提醒。小米焦点通知仅检测协议和授权，不承诺超级岛显示。

## 同步到 Windows

安装 Windows 1.5.2 后按 [局域网配对说明](LAN.md) 操作。升级沿用 1.5 版数据与配对。Android 17 首次连接需允许局域网权限。Windows 的「专注」可以加入或移出今天，概览列出当日待办。跨端修改使用原有的记录版本比较规则。

新增的亮屏和锁屏隐藏汇总默认不共享。手机设置中勾选「将每日亮屏和锁屏隐藏汇总同步到电脑」后，请让两端同网打开，等待采集和下一轮同步，在 Windows 概览查看。应用汇总约每分钟更新一次，首次、跨日、规则变化时重新读取近七天。旧版接收端可能忽略新字段。共享内容为按日统计，不发送原始亮屏时间点。关闭共享无法撤回已同步的历史副本。

## 实现与边界

- 安卓目标 API 37，最低 API 26，屏幕事件统计需 API 28 及以上。支持窄屏滚动导航、可调整大小的窗口、系统栏和输入法避让。澎湃版本、Android API 和厂商授权分别检测。
- 日统计查询由后台队列执行，结果短时缓存。应用时段按时间排序后扫描，重叠专注片段只计算一次。未变更的同步快照可复用。Windows 降低应用汇总重建频率，归类发生变化时刷新。
- 未找到小米公开的第三方「屏幕时间」总值读取接口。使用 Android 的 UsageStatsManager 获取已授权事件。原生系统汇总可能采用不同规则，不能保证数字完全一致。
- MiBridge SDK 仅本地下载评估，小米应用加速器要求申请调试权限，未调用厂商性能调度。未接入私有数据库、辅助功能抓取或 Root。
- 已进行 Windows 自动检查、JVM 算法与跨端 TCP 测试。未在澎湃 OS 4 真机上检查厂商通知、桌面小部件、折叠态、实际功耗和跨 Wi-Fi 网络连接。

## 参考

[小米 Android 17 指南](https://dev.mi.com/xiaomihyperos/documentation/detail?pId=2297) · [焦点通知与超级岛](https://dev.mi.com/xiaomihyperos/documentation/detail?pId=2131) · [小部件技术规范](https://dev.mi.com/xiaomihyperos/documentation/detail?pId=1584) · [MiSpeed 接入条件](https://dev.mi.com/xiaomihyperos/documentation/detail?pId=1525) · [Android 使用事件](https://developer.android.com/reference/android/app/usage/UsageEvents.Event) · [Android 局域网权限](https://developer.android.com/privacy-and-security/local-network-permission) · [Google 数字健康](https://support.google.com/android/answer/9346420) · [Microsoft To Do](https://support.microsoft.com/en-us/todo/plan-and-connect-with-microsoft-to-do)
