package local.timeflow

import android.app.*
import android.content.*
import android.os.*
import android.net.Uri
import android.provider.Settings
import org.json.JSONObject

object Hyper {
    const val lan="android.permission.ACCESS_LOCAL_NETWORK"
    fun needsNetwork(c:Context)=Build.VERSION.SDK_INT>=37 && c.checkSelfPermission(lan)!=0
    fun inspect(c:Context):String{
        val brand=listOf(Build.BRAND,Build.MANUFACTURER).any{it.lowercase() in listOf("xiaomi","redmi","poco")}
        val protocol=if(brand)runCatching{Settings.System.getInt(c.contentResolver,"notification_focus_protocol",0)}.getOrDefault(0) else 0
        val enabled=brand&&protocol>0&&runCatching{
            val extras=Bundle().apply{putString("package",c.packageName)}
            c.contentResolver.call(Uri.parse("content://miui.statusbar.notification.public"),"canShowFocus",null,extras)
                ?.getBoolean("canShowFocus",false)==true
        }.getOrDefault(false)
        val mgr=c.getSystemService(NotificationManager::class.java)
        val promotion=if(Build.VERSION.SDK_INT>=36&&mgr.canPostPromotedNotifications())"可用" else "普通通知"
        val exact=if(Build.VERSION.SDK_INT<31||c.getSystemService(AlarmManager::class.java).canScheduleExactAlarms())"可用" else "未授权，提醒可能延迟"
        val focus=when{!brand->"非小米设备";protocol==0->"未检测到协议";enabled->"协议 $protocol · 已授权";else->"协议 $protocol · 未获授权"}
        return listOf("${Build.MANUFACTURER} ${Build.MODEL} · Android ${Build.VERSION.RELEASE}",
            "系统版本  ${Build.DISPLAY}","小米焦点通知  $focus","系统实时更新  $promotion",
            "到期提醒  "+if(mgr.areNotificationsEnabled())exact else "通知已关闭",
            "局域网权限  "+if(needsNetwork(c))"待授权" else "可用").joinToString("\n")
    }
    fun timer(c:Context,t:JSONObject?){
        val mgr=c.getSystemService(NotificationManager::class.java)
        if(t==null||!t.isNull("Held")||t.ms("Due")<=System.currentTimeMillis()||!mgr.areNotificationsEnabled()){
            mgr.cancel(42);return
        }
        mgr.createNotificationChannel(NotificationChannel("running","进行中的倒计时",NotificationManager.IMPORTANCE_DEFAULT).apply{
            setSound(null,null);enableVibration(false)
        })
        val open=PendingIntent.getActivity(c,1,Intent(c,MainActivity::class.java).setAction("local.timeflow.TIMER").addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),PendingIntent.FLAG_IMMUTABLE)
        val builder=Notification.Builder(c,"running")
            .setContentTitle(if(t.optBoolean("Rest"))"TimeFlow · 休息中" else "TimeFlow · 专注中")
            .setContentText("点按返回计时器").setContentIntent(open)
            .setSmallIcon(android.R.drawable.ic_menu_recent_history).setCategory(Notification.CATEGORY_STOPWATCH)
            .setOnlyAlertOnce(true).setOngoing(true).setWhen(t.ms("Due")).setShowWhen(true)
            .setUsesChronometer(true).setChronometerCountDown(true)
            .setTimeoutAfter(maxOf(1L,t.ms("Due")-System.currentTimeMillis()))
        if(Build.VERSION.SDK_INT>=36)builder.setRequestPromotedOngoing(true)
        runCatching{mgr.notify(42,builder.build())}
    }
}
