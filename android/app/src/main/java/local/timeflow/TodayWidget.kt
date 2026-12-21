package local.timeflow

import android.app.PendingIntent
import android.appwidget.*
import android.content.*
import android.widget.RemoteViews
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import org.json.JSONObject

class TodayWidget:AppWidgetProvider(){
    override fun onUpdate(context:Context,manager:AppWidgetManager,ids:IntArray){
        val result=goAsync()
        Thread{
            try{
                val state=JSONObject(context.getSharedPreferences("flow",0).getString("state","{}")!!)
                update(context,state)
            }finally{result.finish()}
        }.start()
    }
    companion object {
        fun update(c:Context,state:JSONObject){
            val manager=AppWidgetManager.getInstance(c)?:return
            val component=ComponentName(c,TodayWidget::class.java)
            if(manager.getAppWidgetIds(component).isEmpty())return
            val pkg=c.packageName
            fun id(name:String)=c.resources.getIdentifier(name,"id",pkg)
            val card=RemoteViews(pkg,c.resources.getIdentifier("today_widget","layout",pkg))
            val date=LocalDate.now()
            val start=midnight(date)
            val end=midnight(date.plusDays(1))
            val total=state.rows("Rounds").asSequence().filter{!it.timer.optBoolean("Rest")&&it.ms("End")>start&&it.timer.ms("Start")<end}
                .sumOf{r->r.pieces().sumOf{it.clip(start,end)?.length?:0L}}
            val count=state.rows("Tasks").count{!it.optBoolean("Done")&&it.optString("Today")==date.toString()}
            val clock=state.optJSONObject("clock")
            val detail=when{
                clock==null->"今日待办 $count 项    ·    开始专注  ›"
                !clock.isNull("Held")->"已暂停    ·    返回计时  ›"
                clock.ms("Due")<=System.currentTimeMillis()->"本轮已结束    ·    查看记录  ›"
                else->(if(clock.optBoolean("Rest"))"休息" else "专注")+"至 "+local(clock.ms("Due")).format(DateTimeFormatter.ofPattern("HH:mm"))+"    ·    返回计时  ›"
            }
            card.setTextViewText(id("today_heading"),"TimeFlow    ·    "+date.format(DateTimeFormatter.ofPattern("M 月 d 日")))
            card.setTextViewText(id("today_minutes"),"今日专注 "+total/60000+" 分钟")
            card.setTextViewText(id("today_action"),detail)
            val open=Intent(c,MainActivity::class.java).setAction("local.timeflow.TIMER").addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP)
            card.setOnClickPendingIntent(id("today_card"),PendingIntent.getActivity(c,3,open,PendingIntent.FLAG_IMMUTABLE))
            manager.updateAppWidget(component,card)
        }
    }
}
