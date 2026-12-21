package local.timeflow

import android.app.*
import android.app.usage.*
import android.content.*
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.os.*
import android.provider.Settings
import android.text.InputType
import android.view.*
import android.widget.*
import org.json.JSONObject
import java.time.*
import java.time.format.DateTimeFormatter
import java.util.Locale

class Reminder:BroadcastReceiver(){
    override fun onReceive(c:Context,i:Intent){
        val state=JSONObject(c.getSharedPreferences("flow",0).getString("state","{}")!!)
        val clock=state.optJSONObject("clock")?:return
        if(!state.optBoolean("notify",true))return
        if(!clock.isNull("Held")||clock.ms("Due")>System.currentTimeMillis())return
        val mgr=c.getSystemService(NotificationManager::class.java)
        mgr.createNotificationChannel(NotificationChannel("timer","计时提醒",NotificationManager.IMPORTANCE_DEFAULT))
        val open=PendingIntent.getActivity(c,0,Intent(c,MainActivity::class.java),PendingIntent.FLAG_IMMUTABLE)
        mgr.cancel(42)
        TodayWidget.update(c,state)
        val quiet=!state.optBoolean("sound",true)
        mgr.createNotificationChannel(NotificationChannel("quiet","静音提醒",NotificationManager.IMPORTANCE_LOW))
        val n=Notification.Builder(c,if(quiet)"quiet" else "timer").setContentTitle("TimeFlow")
            .setContentText(if(clock.optBoolean("Rest"))"休息结束" else "本轮完成，休息一下吧")
            .setSmallIcon(android.R.drawable.ic_menu_recent_history).setContentIntent(open).setAutoCancel(true).build()
        try{mgr.notify(1,n)}catch(_:SecurityException){}
    }
}
class MainActivity:Activity(){
    private val model by lazy {Model(JSONObject(getSharedPreferences("flow",0).getString("state","{}")!!))}
    private val db get()=model.db
    private val handler=Handler(Looper.getMainLooper())
    private val now get()=System.currentTimeMillis()
    private val today get()=LocalDate.now()
    private var day=LocalDate.now()
    private var span=7
    private var reviewLimit=30
    private var tab=0
    private lateinit var body:LinearLayout
    private var clock:TextView?=null
    private var output:String?=null
    private val teal=Color.rgb(18,118,104)
    private fun dp(x:Int)=(x*resources.displayMetrics.density).toInt()
    private fun toast(s:String)=Toast.makeText(this,s,Toast.LENGTH_SHORT).show()
    private var resumed=false
    private var busy=false
    private var nextSync=0L
    private var lastHost=""
    private var syncStatus="等待同步"
    private var statusLine:TextView?=null
    private val prefs get()=getSharedPreferences("pair",0)
    private fun persist(){
        wireCache=null
        getSharedPreferences("flow",0).edit().putString("state",db.toString()).apply()
    }
    private fun goalFor(date:LocalDate):Int{
        val map=db.optJSONObject("goalHistory")?:return db.optInt("goal",100)
        val id=map.keys().asSequence().filter{it<=date.toString()}.maxOrNull()?:return db.optInt("goal",100)
        return map.getJSONObject(id).optInt("Minutes",100)
    }
    private var generation=0
    private val workQueue=java.util.concurrent.Executors.newSingleThreadExecutor()
    private var lastStatsRefresh=0L
    private var lastFullDate:LocalDate?=null
    private var recentKey=""
    private var wireCache:String?=null
    private var wireDate=""
    private data class UsageView(val date:LocalDate,val items:List<Piece>,val screen:ScreenDay,val loaded:Long)
    private var cachedView:UsageView?=null
    private fun dayData(next:(UsageView)->Unit){
        val date=day
        val cached=cachedView
        if(cached!=null&&cached.date==date&&SystemClock.elapsedRealtime()-cached.loaded<30000){
            next(cached);return
        }
        val token=generation
        val pending=label("正在读取系统记录…")
        val keep=db.optBoolean("keepHistory")
        val since=db.optLong("archiveFrom")
        workQueue.execute{
            val result=runCatching{
                val start=midnight(date)
                val end=minOf(midnight(date.plusDays(1)),now)
                val screen=ScreenDay(start,end)
                val live=usagePieces(start,end,screen)
                val items=if(!keep)live else UsageArchive(applicationContext).use{store->
                    val cutoff=store.cutoff()
                    store.read(start,minOf(cutoff,end))+live.mapNotNull{it.clip(maxOf(start,cutoff,since),end)}
                }
                UsageView(date,items,screen.finish(),SystemClock.elapsedRealtime())
            }
            handler.post{
                if(token!=generation||isDestroyed||!canReadApps())return@post
                result.onSuccess{
                    pending.visibility=View.GONE
                    cachedView=it
                    next(it)
                }.onFailure{pending.text="暂时无法读取。请解锁设备并检查使用情况权限。"}
            }
        }
    }
    private fun screenSummary(s:ScreenDay){
        if(Build.VERSION.SDK_INT<28||!s.seen){
            label("系统未提供这一天的屏幕事件，无法计算交互时长。",13);return
        }
        label("交互亮屏 "+duration(s.interactiveMs)+"   ·   点亮 "+s.wakes+" 次",18)
        label("锁屏隐藏 "+s.dismissals+" 次"+if(s.partial)"  ·  起始事件缺失，时长仅含已知区间" else "",14)
        label("来源为安卓系统事件，包含锁屏交互。锁屏隐藏不一定是主动解锁。",12)
    }
    private fun devicePanel(){
        label("澎湃 OS 与安卓系统",19)
        val details=label("正在检查本机能力…")
        val token=generation
        workQueue.execute{
            val message=runCatching{Hyper.inspect(this)}.getOrDefault("无法读取系统状态")
            handler.post{if(generation==token)details.text=message}
        }
        fun open(intent:Intent){
            runCatching{startActivity(intent)}.onFailure{toast("当前系统不支持此入口，请从系统设置打开。")}
        }
        val controls=row()
        val uri=android.net.Uri.parse("package:"+packageName)
        button("使用情况",controls){open(Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS))}
        button("通知设置",controls){open(Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE,packageName))}
        button("应用与省电",controls){open(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS,uri))}
        if(Build.VERSION.SDK_INT>=31&&!getSystemService(AlarmManager::class.java).canScheduleExactAlarms())
            button("允许更准时的到期提醒"){open(Intent(Settings.ACTION_REQUEST_SCHEDULE_EXACT_ALARM,uri))}
        if(Hyper.needsNetwork(this))button("授权局域网连接"){requestPermissions(arrayOf(Hyper.lan),43)}
        val share=CheckBox(this).apply{text="将每日亮屏和锁屏隐藏汇总同步到电脑";isChecked=db.optBoolean("shareScreen")}
        body.addView(share)
        share.setOnCheckedChangeListener{_,on->
            db.put("shareScreen",on)
            val days=db.optJSONObject("phoneDay")
            if(!on)days?.keys()?.forEach{days.optJSONObject(it)?.remove("Screen")}
            lastStatsRefresh=0;persist()
        }
        label("关闭后停止发送新指标。普通倒计时使用系统通知，不需要小米账号。",13)
    }
    override fun onDestroy(){workQueue.shutdownNow();super.onDestroy()}
    override fun onNewIntent(intent:Intent){
        super.onNewIntent(intent)
        if(intent.action=="local.timeflow.TIMER"){tab=0;render()}
    }
    override fun onRequestPermissionsResult(code:Int,permissions:Array<out String>,grants:IntArray){
        super.onRequestPermissionsResult(code,permissions,grants)
        if(code==43){nextSync=0;render()}
        if(code==42&&grants.firstOrNull()==0)save()
    }
    private fun todayPlan(){
        val tasks=db.rows("Tasks").filter{!it.optBoolean("Done")&&it.optString("Today")==today.toString()}
        if(tasks.isEmpty())return
        label("我的一天 · 待办 "+tasks.size,19)
        for(item in tasks.take(5)){
            button(item.getString("Title")+"    "+item.getInt("Minutes")+" 分钟"){
                start(item.getString("Title"),item.getInt("Minutes"),item.key)
            }
        }
    }

    private fun syncPanel(){
        label("局域网自动同步",19)
        val paired=prefs.contains("key")
        statusLine=label(if(paired)syncStatus else "未配对 · 请先在 Windows 设置中开启")
        if(paired){
            button("立即检查"){nextSync=0;attemptSync()}
            button("断开并清除本机配对"){prefs.edit().clear().apply();lastHost="";syncStatus="等待同步";render()}
        }else{
            label("同一私人网络下，两端打开时自动同步日记、任务、轮次、目标、评分、节奏和近期可见应用的每日用时。")
            val code=field("电脑显示的 32 位配对码")
            code.inputType=InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD
            val ip=field("电脑 IPv4，留空自动发现")
            button("配对并自动同步",active=true){
                val key=code.text.toString().filterNot{it.isWhitespace()||it=='-'}
                val addr=ip.text.toString().trim()
                if(!key.matches(Regex("[a-fA-F0-9]{32}"))||addr.isNotBlank()&&!Lan.localIp(addr))toast("配对码或局域网地址格式不正确")
                else {
                    prefs.edit().putString("key",key).putString("host",addr).apply()
                    if(Hyper.needsNetwork(this))requestPermissions(arrayOf(Hyper.lan),43)
                    nextSync=0;render();attemptSync()
                }
            }
        }
    }
    private fun attemptSync(){
        if(!resumed||busy||SystemClock.elapsedRealtime()<nextSync)return
        val code=prefs.getString("key",null)?:return
        if(Hyper.needsNetwork(this)){
            statusLine?.text="等待局域网授权";nextSync=SystemClock.elapsedRealtime()+5000;return
        }
        val fixed=prefs.getString("host","").orEmpty()
        val cached=lastHost
        busy=true
        val snapshot=try{
            db.optJSONObject("phoneDay")?.let{map->map.keys().asSequence().toList().filter{it<today.minusDays(6).toString()}.forEach{map.remove(it)}}
            if(!canReadApps()||db.optBoolean("trackingOff"))db.remove("phoneDay")
            val id=today.toString()+"-"+canReadApps()
            if(wireDate!=id)wireCache=null
            wireCache?:Replica(db).snapshot().toString().also{payload->
                persist();wireCache=payload;wireDate=id
            }
        }catch(e:Exception){busy=false;nextSync=SystemClock.elapsedRealtime()+30000;return}
        val shareScreen=db.optBoolean("shareScreen")
        val fullRefresh=lastStatsRefresh==0L||lastFullDate!=today
        val refresh=fullRefresh||SystemClock.elapsedRealtime()-lastStatsRefresh>=60000L
        val settings=JSONObject().apply{
            for(k in listOf("appRules","profiles","trackingOff"))put(k,db.opt(k))
        }.toString()
        Thread{
            val result=runCatching{
                val state=JSONObject(snapshot)
                val rules=JSONObject(settings)
                val days=JSONObject()
                if(canReadApps()&&!rules.optBoolean("trackingOff")&&(refresh||settings!=recentKey)){
                    val currentDay=today
                    val n=if(recentKey!=settings||fullRefresh)7 else 1
                    val start=currentDay.minusDays(n-1L)
                    val end=now
                    val screens=List(n){i->
                        val date=start.plusDays(i.toLong())
                        ScreenDay(midnight(date),minOf(end,midnight(date.plusDays(1))))
                    }
                    val events=usagePieces(midnight(start),end,*screens.toTypedArray())
                    for(i in 0 until n){
                        val date=start.plusDays(i.toLong())
                        val a=midnight(date);val b=midnight(date.plusDays(1))
                        val items=events.mapNotNull{it.clip(a,b)}.filter{included(rules,it.title)}
                        val totals=JSONObject()
                        for((pkg,parts) in items.groupBy{it.title}.toSortedMap())totals.put(pkg,parts.sumOf{it.length})
                        val info=obj("Day" to date.toString(),"Apps" to totals)
                        val screen=screens[i].finish()
                        if(shareScreen&&screen.seen)info.put("Screen",obj("InteractiveMs" to screen.interactiveMs,
                            "Wakes" to screen.wakes,"Dismissals" to screen.dismissals,"Partial" to screen.partial))
                        days.put(date.toString(),info)
                    }
                }
                var host=fixed.ifBlank{cached}
                var reply=if(host.isNotBlank())runCatching{Lan.sync(host,code,state)}.getOrNull() else null
                if(reply==null&&fixed.isEmpty()){
                    for(addr in Lan.discover()){
                        host=addr
                        reply=runCatching{Lan.sync(addr,code,state)}.getOrNull()
                        if(reply!=null)break
                    }
                }
                Triple(host,reply?:error("offline"),days)
            }
            handler.post{
                busy=false
                nextSync=SystemClock.elapsedRealtime()+15000
                if(isDestroyed||!resumed||prefs.getString("key",null)!=code)return@post
                syncStatus=try{
                    val (host,reply,days)=result.getOrThrow()
                    lastHost=host
                    val count=if(reply.getJSONObject("Rows").length()==0)0 else Replica(db).apply(reply)
                    if(days.length()>0&&shareScreen==db.optBoolean("shareScreen")){
                        lastStatsRefresh=SystemClock.elapsedRealtime();recentKey=settings;lastFullDate=today
                    }
                    val old=db.optJSONObject("phoneDay")?:JSONObject()
                    days.keys().forEach{old.put(it,days.getJSONObject(it))}
                    if(canReadApps()&&!db.optBoolean("trackingOff")){
                        old.keys().asSequence().toList().forEach{key->
                            if(!db.optBoolean("shareScreen"))old.getJSONObject(key).remove("Screen")
                            val apps=old.getJSONObject(key).getJSONObject("Apps")
                            apps.keys().asSequence().toList().filter{!included(db,it)}.forEach{apps.remove(it)}
                        }
                        db.put("phoneDay",old)
                    }
                    if(count>0||days.length()>0)persist()
                    if(count>0){
                        TodayWidget.update(this,db)
                        if(tab==2||tab==4||tab==6||tab==3&&reply.getJSONObject("Rows").keys().asSequence().any{it.startsWith("diary/")})render() else toast("已收到 $count 条更新，切换页面查看")
                    }
                    "已连接 $host · "+time(now)+" · 收到 $count，发送 "+reply.optInt("Sent")
                }catch(e:Exception){"等待电脑 · 请检查私人网络、防火墙或配对码，15 秒后重试"}
                statusLine?.text=syncStatus
            }
        }.start()
    }
    private var archiving=false
    private var nextArchive=0L
    private fun archive(){
        if(archiving||SystemClock.elapsedRealtime()<nextArchive||!db.optBoolean("keepHistory")||db.optBoolean("trackingOff")||!canReadApps())return
        nextArchive=SystemClock.elapsedRealtime()+60000
        archiving=true
        val allowedFrom=db.optLong("archiveFrom")
        val denied=rules().keys().asSequence().filter{rules().getJSONObject(it).optString("policy")=="禁止记录"}.toSet()
        val finish=now-3000
        Thread{
            runCatching{
                UsageArchive(applicationContext).use{store->
                    val cursor=store.cutoff()
                    val start=maxOf(allowedFrom,cursor,finish-7*86400000L)
                    if(finish>start){
                        val parts=usagePieces(start,finish).filter{it.title !in denied}
                        store.append(cursor,finish,parts)
                    }
                }
            }
            handler.post{archiving=false}
        }.start()
    }
    private fun history(start:Long,end:Long):List<Piece>{
        if(!db.optBoolean("keepHistory"))return usagePieces(start,end)
        return UsageArchive(applicationContext).use{store->
            val cut=store.cutoff()
            val saved=store.read(start,minOf(cut,end))
            val live=maxOf(start,cut,db.optLong("archiveFrom"))
            if(live>=end)saved else saved+usagePieces(live,end)
        }
    }

    private fun canReadApps()=getSystemService(AppOpsManager::class.java).checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS,android.os.Process.myUid(),packageName)==AppOpsManager.MODE_ALLOWED
    private fun usagePieces(start:Long,end:Long,vararg screens:ScreenDay):List<Piece>{
        val events=getSystemService(UsageStatsManager::class.java).queryEvents(start-86400000,end)?:return emptyList()
        val e=UsageEvents.Event()
        val pieces=mutableListOf<Piece>()
        var current="";var since=start
        while(events.hasNextEvent()){
            events.getNextEvent(e)
            if(e.eventType in 15..18||e.eventType==26||e.eventType==27)for(screen in screens)screen.event(e.timeStamp,e.eventType)
            val pkg=e.packageName.orEmpty()
            if(e.eventType==1||e.eventType==16||e.eventType==26||e.eventType==27||(e.eventType==2&&current==pkg)){
                if(current.isNotBlank()&&e.timeStamp>since)pieces.add(Piece(since,e.timeStamp,current))
                current=if(e.eventType==1)pkg else ""
                since=maxOf(e.timeStamp,start)
            }
        }
        if(current.isNotBlank()&&end>since)pieces.add(Piece(since,end,current))
        return pieces
    }
    private fun included(state:JSONObject,pkg:String):Boolean {
        val policy=state.optJSONObject("appRules")?.optJSONObject(pkg)?.optString("policy").orEmpty()
        if(policy.isNotEmpty())return policy=="正常"
        return state.optJSONObject("profiles")?.optString(pkg)!="排除统计"
    }
    private fun desktop(){
        val apps=db.optJSONObject("desktopDay")?.optJSONObject(day.toString())?.optJSONObject("Apps")?:return
        val names=apps.keys().asSequence().sortedByDescending{apps.optLong(it)}.toList()
        label("Windows · "+duration(names.sumOf{apps.optLong(it)}),19)
        names.forEach{label(it+"    "+duration(apps.getLong(it)))}
    }

    private fun save(){
        wireCache=null
        getSharedPreferences("flow",0).edit().putString("state",db.toString()).apply()
        TodayWidget.update(this,db)
        val alarm=getSystemService(AlarmManager::class.java)
        val pending=PendingIntent.getBroadcast(this,0,Intent(this,Reminder::class.java),PendingIntent.FLAG_IMMUTABLE)
        alarm.cancel(pending)
        val t=model.current?.takeIf{it.isNull("Held")&&db.optBoolean("notify",true)}
        Hyper.timer(this,t)
        if(t!=null){
            val due=t.ms("Due")
            val exact=Build.VERSION.SDK_INT<31||alarm.canScheduleExactAlarms()
            if(!exact||runCatching{alarm.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP,due,pending)}.isFailure)
                alarm.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP,due,pending)
        }
    }
    private fun change(block:()->Unit){
        block();wireCache=null;cachedView=null;Replica(db).snapshot();save();render()
    }
    private val tick=object:Runnable{
        override fun run(){
            val t=model.current
            if(t!=null){
                val running=t.isNull("Held")
                if(running&&now>=t.ms("Due")){
                    change{model.finish(now)}
                    toast(if(t.optBoolean("Rest"))"休息结束" else "本轮完成")
                }else{
                    val left=(t.ms("Due")-(if(running)now else t.ms("Held"))+999)/1000
                    clock?.text=String.format(Locale.ROOT,"%02d:%02d",left/60,left%60)+if(running)"" else " · 暂停"
                }
            }
            archive()
            attemptSync()
            handler.postDelayed(this,if(model.current!=null)1000L else 3000L)
        }
    }
    override fun onCreate(state:Bundle?){
        super.onCreate(state)
        tab=state?.getInt("tab")?:0
        day=LocalDate.parse(state?.getString("day")?:today.toString())
        render()
    }
    override fun onSaveInstanceState(out:Bundle){
        out.putInt("tab",tab);out.putString("day",day.toString());super.onSaveInstanceState(out)
    }
    override fun onResume(){
        super.onResume();resumed=true;nextSync=0;tick.run()
        if(tab==4||tab==5||tab==6)render()
        if(model.current!=null)save()
    }
    override fun onPause(){handler.removeCallbacks(saveDraft);persist();resumed=false;handler.removeCallbacks(tick);super.onPause()}
    private fun box(horizontal:Boolean=false)=LinearLayout(this).apply{orientation=if(horizontal)0 else 1}
    private fun label(s:String,size:Int=15,parent:LinearLayout=body)=TextView(this).apply{
        text=s;textSize=size.toFloat();setTextColor(if(size>=18)teal else Color.rgb(32,57,54))
        setPadding(dp(6),dp(7),dp(6),dp(7));parent.addView(this)
    }
    private fun row(parent:LinearLayout=body):LinearLayout{
        val line=box(true)
        parent.addView(HorizontalScrollView(this).apply{addView(line);isHorizontalScrollBarEnabled=false})
        return line
    }
    private fun button(s:String,parent:LinearLayout=body,active:Boolean=false,action:()->Unit)=Button(this).apply{
        text=s;textSize=14f;isAllCaps=false;setTextColor(if(active)Color.WHITE else teal)
        background=GradientDrawable().apply{cornerRadius=dp(12).toFloat();setColor(if(active)teal else Color.rgb(222,240,235))}
        setPadding(dp(13),dp(8),dp(13),dp(8));setOnClickListener{action()}
        parent.addView(this,LinearLayout.LayoutParams(if(parent.orientation==0)-2 else -1,-2).apply{setMargins(5,6,5,6)})
    }
    private fun field(h:String,value:String="",numeric:Boolean=false,parent:LinearLayout=body)=EditText(this).apply{
        hint=h;setText(value);textSize=16f
        if(numeric)inputType=InputType.TYPE_CLASS_NUMBER
        parent.addView(this)
    }
    private fun EditText.num(default:Int,max:Int=180)=text.toString().toIntOrNull()?.coerceIn(1,max)?:default
    private fun render(){
        generation++
        clock=null
        val root=box()
        root.setBackgroundColor(Color.rgb(245,249,248))
        root.setOnApplyWindowInsetsListener{v,i->
            val gutter=maxOf(dp(12),(v.width-dp(820))/2)
            if(Build.VERSION.SDK_INT>=30){
                val safe=i.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout() or WindowInsets.Type.ime())
                v.setPadding(gutter+safe.left,safe.top+dp(6),gutter+safe.right,safe.bottom)
            }else v.setPadding(gutter,i.systemWindowInsetTop+dp(6),gutter,i.systemWindowInsetBottom)
            i
        }
        val titles=listOf("专注","任务","统计","日记","应用","设置","概览")
        label("TimeFlow   /   "+titles[tab],22,root)
        val compact=resources.configuration.screenWidthDp<380||resources.configuration.fontScale>1.15f
        val menu=if(compact)row(root)else box(true).also{root.addView(it)}
        titles.forEachIndexed{i,s->button(s,menu,tab==i){tab=i;render()}.apply{
            minWidth=dp(48);minimumWidth=dp(48);setPadding(0,dp(7),0,dp(7))
            layoutParams=LinearLayout.LayoutParams(if(compact)dp(68)else 0,-2,if(compact)0f else 1f).apply{setMargins(3,6,3,6)}
        }}
        body=box()
        root.addView(ScrollView(this).apply{addView(body)},LinearLayout.LayoutParams(-1,0,1f))
        setContentView(root)
        if(tab in 2..4||tab==6){
            val dates=row()
            button("前一天",dates){day=day.minusDays(1);render()}
            button(day.toString(),dates,true){
                DatePickerDialog(this,{_,y,m,d->day=LocalDate.of(y,m+1,d);render()},day.year,day.monthValue-1,day.dayOfMonth)
                    .apply{datePicker.maxDate=now}.show()
            }
            button("今天",dates){day=today;render()}
        }
        when(tab){0->focus();1->tasks();2->report();3->notes();4->apps();5->settings();6->overview()}
    }
    private fun start(title:String,n:Int,id:String?=null){
        if(model.current!=null){toast("请先结束当前计时");return}
        change{model.start(title,n,now,id);tab=0}
        if(Build.VERSION.SDK_INT>=33&&checkSelfPermission("android.permission.POST_NOTIFICATIONS")!=0)
            requestPermissions(arrayOf("android.permission.POST_NOTIFICATIONS"),42)
    }
    private fun focus(){
        val t=model.current
        val todayMs=work().flatMap{it.pieces()}.sumOf{it.clip(midnight(today),midnight(today.plusDays(1)))?.length?:0L}
        label("今日 "+duration(todayMs)+"  /  目标 "+goalFor(today)+" 分钟",18)
        label("本组已完成 "+model.cycle+" / "+db.optInt("every",4)+" 轮")
        if(t==null){
            if(db.optBoolean("offer")){
                val line=row()
                button("休息 "+model.restLength+" 分钟",line,true){change{model.breakTime(now,false)}}
                button("跳过",line){change{model.breakTime(now,true)}}
            }
            todayPlan()
            val title=field("本轮打算做什么？")
            val n=field("分钟","25",true)
            val line=row()
            for(m in listOf(15,25,50))button("$m 分钟",line){n.setText(m.toString())}
            button("开始专注",active=true){start(title.text.toString(),n.num(25))}
        }else{
            label(t.getString("Title"),20)
            clock=label("…",44)
            val line=row()
            button(if(t.isNull("Held"))"暂停" else "继续",line,true){change{model.toggle(now)}}
            button("+5 分钟",line){change{t.put("Extra",t.optInt("Extra")+5).put("Due",stamp(t.ms("Due")+300000))}}
            button("提前结束",line){change{model.finish(now)}}
            if(!t.optBoolean("Rest")&&t.isNull("Held"))button("记录打断 · "+t.rows("Events").size){
                val reasons=arrayOf("消息","来电","临时事务","主动离开","其他")
                AlertDialog.Builder(this).setItems(reasons){_,i->if(model.current===t)change{
                    t.add("Events",obj("At" to stamp(now),"Reason" to reasons[i]))
                }}.show()
            }
        }
        label("最近记录",19)
        model.rounds.sortedByDescending{it.ms("End")}.take(10).forEach{
            label(time(it.timer.ms("Start"))+"  "+it.timer.getString("Title")+"  ·  "+duration(it.net())+
                if(it.optBoolean("Skipped"))" 跳过" else if(it.optBoolean("Completed"))" 完成" else " 提前结束")
        }
    }
    private fun tasks(){
        todayPlan()
        label("全部任务",19)
        val title=field("任务名称");val proj=field("项目");val targets=field("目标应用包名，逗号分隔")
        label("每轮分钟 / 预计轮数")
        val mins=field("每轮分钟","25",true);val count=field("预计轮数","3",true)
        button("添加任务",active=true){
            if(title.text.isBlank())toast("请输入名称") else change{
                db.add("Tasks",obj("Id" to uid(),"Title" to title.text.toString(),"Project" to proj.text.toString(),
                    "Minutes" to mins.num(25),"Count" to count.num(3,99),"Done" to false,"Targets" to targets.text.toString()))
            }
        }
        val groups=work().groupBy{it.timer.optString("TaskId")}
        for(t in db.rows("Tasks").sortedWith(compareBy({it.optBoolean("Done")},{it.optString("Today")!=today.toString()}))){
            val history=groups[t.key].orEmpty()
            label(t.optString("Project")+"  "+t.getString("Title"),18)
            label("完成 "+history.count{it.optBoolean("Completed")}+"/"+t.getInt("Count")+" 轮 · "+duration(history.sumOf{it.net()}))
            val line=row()
            label("预计 "+(t.getInt("Minutes")*t.getInt("Count"))+" 分钟")
            if(!t.optBoolean("Done"))button("开始",line,true){start(t.getString("Title"),t.getInt("Minutes"),t.key)}
            val chosen=t.optString("Today")==today.toString()
            if(!t.optBoolean("Done"))button(if(chosen)"移出今天" else "加入今天",line,chosen){change{
                if(chosen)t.remove("Today")else t.put("Today",today.toString())
            }}
            button(if(t.optBoolean("Done"))"重新打开" else "标记完成",line){change{t.put("Done",!t.optBoolean("Done"))}}
        }
    }
    private fun time(at:Long)=local(at).format(DateTimeFormatter.ofPattern("MM/dd HH:mm"))
    private fun work()=model.rounds.filterNot{it.timer.optBoolean("Rest")}
    private fun recap(from:Long,to:Long):String{
        val all=work()
        val rounds=all.filter{it.ms("End") in from until to}
        val net=all.flatMap{it.pieces()}.sumOf{it.clip(from,to)?.length?:0L}
        val done=rounds.count{it.optBoolean("Completed")}
        val rate=if(rounds.isEmpty())"—" else "${done*100/rounds.size}%"
        return "净专注 "+duration(net)+" · 完成 $done/${rounds.size} 轮 · 完成率 "+rate
    }
    private val saveDraft=Runnable{persist()}
    private fun watchNote(field:EditText,id:String,date:String){
        field.addTextChangedListener(object:android.text.TextWatcher{
            override fun beforeTextChanged(s:CharSequence?,start:Int,count:Int,after:Int){}
            override fun onTextChanged(s:CharSequence?,start:Int,before:Int,count:Int){}
            override fun afterTextChanged(text:android.text.Editable?){
                wireCache=null
                val body=text.toString()
                val existing=db.rows("Notes").find{it.key==id}
                if(existing==null&&body.isBlank())return
                val note=existing?:obj("Id" to id,"Day" to date).also{db.add("Notes",it)}
                note.put("Body",body).put("Edited",stamp(now))
                handler.removeCallbacks(saveDraft);handler.postDelayed(saveDraft,600)
            }
        })
    }
    private fun notes(){
        val noteDay=day.toString()
        val text=field("记录这一天…")
        val beforeEdit=db.rows("Notes").filter{it.optString("Day")==noteDay}.reversed()
        watchNote(text,uid(),noteDay)
        text.minLines=4
        val summary=recap(midnight(day),midnight(day.plusDays(1)))
        label(summary)
        button("插入回顾"){if(!text.text.contains(summary))text.append("\n【专注回顾】$summary")}
        button("自动保存 · 完成编辑",active=true){persist();render()}
        beforeEdit.forEach{n->
            label(time(n.ms("Edited")),18)
            val edit=field("正文",n.getString("Body"))
            watchNote(edit,n.key,noteDay)
            db.rows("noteHistory").filter{it.key==n.key}.takeLast(5).forEach{old->
                button("同步前版本 · "+time(old.ms("Edited"))){
                    AlertDialog.Builder(this).setMessage(old.getString("Body")).setPositiveButton("另存为新日记"){_,_->change{
                        db.add("Notes",obj("Id" to uid(),"Day" to day.toString(),"Body" to old.getString("Body"),"Edited" to stamp(now)))
                    }}.setNegativeButton("关闭",null).show()
                }
            }
            button("完成修改"){persist();render()}
        }
    }

    private fun report(){
        val line=row()
        for(n in listOf(1,7,30,365))button("$n 天",line,span==n){span=n;render()}
        val start=day.minusDays(span-1L)
        val from=midnight(start);val to=midnight(day.plusDays(1))
        val all=work()
        val done=all.filter{it.ms("End") in from until to}.sortedByDescending{it.ms("End")}
        val parts=all.flatMap{it.pieces()}.mapNotNull{it.clip(from,to)}
        val events=all.flatMap{it.timer.rows("Events")}.filter{it.ms("At") in from until to}
        val rests=model.rounds.filter{it.timer.optBoolean("Rest")&&it.ms("End") in from until to}
        label(recap(from,to),19)
        val previousStart=midnight(start.minusDays(span.toLong()))
        val prev=all.flatMap{it.pieces()}.sumOf{it.clip(previousStart,from)?.length?:0L}
        val difference=parts.sumOf{it.length}-prev
        label("较前 "+span+" 天"+(if(difference>=0)"增加 " else "减少 ")+duration(kotlin.math.abs(difference))+" · 活跃天数见下方年历")
        val pauses=done.flatMap{it.timer.rows("Pauses")}.sumOf{it.ms("End")-it.ms("Start")}
        label("打断 ${events.size} 次 · 暂停 "+duration(pauses)+" · 休息 "+duration(rests.sumOf{it.net()})+" · 跳过 "+rests.count{it.optBoolean("Skipped")}+" 次")
        events.groupingBy{it.optString("Reason")}.eachCount().forEach{(reason,n)->label("$reason   $n 次")}
        val days=LongArray(span)
        val heat=LongArray(168)
        for(p in parts){
            var cursor=p.start
            while(cursor<p.end){
                val local=local(cursor)
                val next=minOf(p.end,local.withMinute(0).withSecond(0).withNano(0).plusHours(1).toInstant().toEpochMilli())
                days[(local.toLocalDate().toEpochDay()-start.toEpochDay()).toInt()]+=next-cursor
                heat[(local.dayOfWeek.value-1)*24+local.hour]+=next-cursor
                cursor=next
            }
        }
        label("达标 "+days.indices.count{days[it]>=goalFor(start.plusDays(it.toLong()))*60000L}+" 天 · 日均 "+duration(days.sum()/span),18)
        label("周一至周日 · 0—23 时")
        val peak=heat.maxOrNull()!!.coerceAtLeast(1)
        for(w in 0..6){
            val cells=box(true);body.addView(cells)
            for(h in 0..23){
                val v=heat[w*24+h]
                cells.addView(View(this).apply{
                    setBackgroundColor(teal);alpha=.08f+.92f*v/peak
                    contentDescription="周${w+1} $h 时 "+duration(v)
                    setOnClickListener{toast(contentDescription.toString())}
                },LinearLayout.LayoutParams(0,dp(16),1f).apply{setMargins(1,1,1,1)})
            }
        }
        if(span<=30){
            for(i in days.indices.reversed()){
                label(start.plusDays(i.toLong()).toString()+"     "+duration(days[i]))
                body.addView(ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal).apply{
                    max=(days.maxOrNull()!!/1000).toInt().coerceAtLeast(1);progress=(days[i]/1000).toInt()
                })
            }
        }else{
            days.indices.groupBy{java.time.YearMonth.from(start.plusDays(it.toLong()))}.forEach{(m,indexes)->
                label("$m     "+duration(indexes.sumOf{days[it]}))
            }
        }
        val tasks=db.rows("Tasks").associateBy{it.key}
        yearView()
        label("项目与轮长",19)
        done.groupBy{tasks[it.timer.optString("TaskId")]?.optString("Project").orEmpty().ifBlank{"未分项目"}}.forEach{(k,v)->label(k+"   "+duration(v.sumOf{it.net()}))}
        done.groupBy{it.timer.optInt("Minutes")}.forEach{(k,v)->label("$k 分钟 · 完成 "+v.count{it.optBoolean("Completed")}+"/"+v.size)}
        val reviews=db.rows("Reviews").associateBy{it.key}
        val ratings=done.mapNotNull{reviews[it.key]?.optInt("Stars")}
        if(ratings.isNotEmpty())label("平均评分 "+String.format("%.1f",ratings.average())+" · ${ratings.size} 轮")
        button("导出 CSV"){
            val csv=StringBuilder("\uFEFF开始,结束,标题,净秒数,完成,打断次数\r\n")
            done.forEach{r->
                var title=r.timer.getString("Title").replace("\"","\"\"")
                if(title.trimStart().firstOrNull() in listOf('=','+','-','@'))title="'"+title
                csv.append(r.timer.getString("Start")+","+r.getString("End")+",\""+title+"\","+r.net()/1000+","+r.optBoolean("Completed")+","+r.timer.rows("Events").size+"\r\n")
            }
            write(csv.toString(),"csv")
        }
        label("轮次回顾 · 点按评分",18)
        done.take(reviewLimit).forEach{r->
            val old=reviews[r.key]
            button(time(r.timer.ms("Start"))+"  "+r.timer.optString("Title")+"  "+duration(r.net())+"  "+(old?.optString("Stars")?:"")+"★"){
                val fields=box()
                val stars=field("1–5 分",old?.optString("Stars")?:"5",true,fields)
                val note=field("本轮备注",old?.optString("Text")?:"",false,fields)
                AlertDialog.Builder(this).setView(fields).setPositiveButton("保存"){_,_->change{
                    val v=old?:obj("Id" to r.key).also{db.add("Reviews",it)}
                    v.put("Stars",stars.num(5,5)).put("Text",note.text.toString())
                }}.show()
            }
        }
        if(done.size>reviewLimit)button("加载更多"){reviewLimit+=30;render()}
    }
    private fun rules()=db.optJSONObject("appRules")?:JSONObject().also{db.put("appRules",it)}
    private fun category(pkg:String,at:Long):String{
        val rule=rules().optJSONObject(pkg)
        val manual=rule?.rows("changes")?.lastOrNull{it.optLong("at")<=at}?.optString("value")
            ?:rule?.optString("category").orEmpty().ifBlank{db.optJSONObject("profiles")?.optString(pkg).orEmpty()}
        if(manual.isNotBlank()&&manual!="排除统计")return manual
        if(!db.optBoolean("autoClass",true))return "未分类"
        return when{
            listOf("tencent.mm","whatsapp","telegram","messenger","mobileqq").any{pkg.contains(it)}->"社交"
            listOf("office","docs","notion","mail","teams","slack").any{pkg.contains(it)}->"工作"
            listOf("youtube","music","bilibili","aweme","spotify").any{pkg.contains(it)}->"娱乐"
            listOf("reader","kindle","duolingo","anki").any{pkg.contains(it)}->"学习"
            else->"未分类"
        }
    }
    private fun displayName(pkg:String)=rules().optJSONObject(pkg)?.optString("name").orEmpty().ifBlank{
        runCatching{packageManager.getApplicationLabel(packageManager.getApplicationInfo(pkg,0)).toString()}.getOrDefault(pkg)
    }
    private fun editApps(list:List<String>){
        if(list.isEmpty()){toast("请选择应用");return}
        val one=list.size==1
        val old=if(one)rules().optJSONObject(list.first()) else null
        val form=box()
        val title=if(one)field("显示名称",displayName(list.first()),false,form)else null
        val group=field("一级 / 二级，留空不改",if(one)category(list.first(),now) else "",false,form)
        val tags=field("标签，用逗号分隔",old?.optString("tags").orEmpty(),false,form)
        val choices=if(one)listOf("替换","添加","移除") else listOf("添加","移除","替换")
        fun spinner(options:List<String>,current:String):Spinner{
            val view=Spinner(this)
            view.adapter=ArrayAdapter(this,android.R.layout.simple_spinner_dropdown_item,options)
            view.setSelection(options.indexOf(current).coerceAtLeast(0))
            form.addView(view)
            return view
        }
        val tagAction=spinner(choices,choices.first())
        val mode=spinner(listOf("记录策略不变","正常","排除统计","禁止记录"),old?.optString("policy").orEmpty())
        val future=CheckBox(this).apply{text="分类仅从现在生效"}
        form.addView(future)
        label("禁止记录将阻止本应用新增归档及共享该应用，系统的使用统计仍由安卓管理。",13,form)
        AlertDialog.Builder(this).setTitle(if(one)list.first() else "批量编辑 "+list.size+" 项")
            .setView(ScrollView(this).apply{addView(form)}).setPositiveButton("保存"){_,_->
                val parts=group.text.toString().split('/','／').map{it.trim()}.filter{it.isNotEmpty()}
                if(parts.size>2){toast("最多两级分类");return@setPositiveButton}
                change{
                    fun tokens(s:String)=s.split(',','，').map{it.trim()}.filter{it.isNotBlank()}.toSet()
                    for(pkg in list){
                        val v=rules().optJSONObject(pkg)?:JSONObject()
                        if(title!=null)v.put("name",title.text.toString())
                        val current=tokens(v.optString("tags"))
                        val set=tokens(tags.text.toString())
                        val next=when(tagAction.selectedItem.toString()){"添加"->current+set;"移除"->current-set;else->set}
                        v.put("tags",next.joinToString(","))
                        if(parts.isNotEmpty()){
                            val cat=parts.joinToString(" / ")
                            if(future.isChecked)v.add("changes",obj("at" to now,"value" to cat))
                            else v.put("category",cat).remove("changes")
                        }
                        if(mode.selectedItemPosition!=0)v.put("policy",mode.selectedItem.toString())
                        rules().put(pkg,v)
                        if(!included(db,pkg)){
                            val days=db.optJSONObject("phoneDay")
                            days?.keys()?.forEach{days.optJSONObject(it)?.optJSONObject("Apps")?.remove(pkg)}
                        }
                    }
                }
            }.setNegativeButton("取消",null).show()
    }
    private fun palette()=db.optJSONObject("palette")?:JSONObject().also{db.put("palette",it)}
    private fun categories(packages:List<String>){
        val existing=mutableSetOf<String>()
        existing.addAll(palette().keys().asSequence())
        for(pkg in packages){
            val name=category(pkg,now)
            existing.add(name)
            existing.addAll(rules().optJSONObject(pkg)?.rows("changes").orEmpty().map{it.optString("value")})
        }
        existing.addAll(existing.map{it.substringBefore(" / ")})
        val names=existing.filter{it.isNotBlank()&&it!="未分类"}.sorted()
        val choices=listOf("＋ 新建分类")+names
        AlertDialog.Builder(this).setTitle("分类管理").setItems(choices.toTypedArray()){_,i->
            val old=if(i==0)"" else choices[i]
            val panel=box()
            val name=field("一级 / 二级",old,false,panel)
            val color=field("颜色 #RRGGBB",palette().optString(old,"#14796C"),false,panel)
            val preview=label("颜色预览",16,panel)
            val row=row(panel)
            for(hex in listOf("#14796C","#A04A19","#395E9D","#794195","#52656B")){
                val pick=button("●",row){color.setText(hex);preview.setTextColor(Color.parseColor(hex))}
                pick.setTextColor(Color.parseColor(hex))
            }
            fun update(remove:Boolean){
                val parts=name.text.toString().split('/','／').map{it.trim()}.filter{it.isNotEmpty()}
                val next=if(remove)"未分类" else parts.joinToString(" / ")
                val hex=color.text.toString().trim()
                val children=names.filter{it.startsWith(old+" / ")}
                if(children.isNotEmpty()&&(remove||parts.size>1)){toast("请先调整子分类");return}
                if(!remove&&(parts.size !in 1..2||next=="未分类"||!hex.matches(Regex("#[A-Fa-f0-9]{6}")))){toast("请输入一到两级名称和有效颜色");return}
                if(!remove&&old!=next&&names.contains(next)){toast("已存在同名分类");return}
                fun rename(v:String)=when{
                    old.isEmpty()->v
                    v==old->next
                    v.startsWith(old+" / ")->next+v.removePrefix(old)
                    else->v
                }
                change{
                    if(old.isNotEmpty()&&old!=next){
                        for(pkg in packages){
                            val rule=rules().optJSONObject(pkg)?:JSONObject()
                            val base=rule.optString("category").ifBlank{category(pkg,0L)}
                            if(rename(base)!=base)rule.put("category",rename(base))
                            for(event in rule.rows("changes"))event.put("value",rename(event.getString("value")))
                            rules().put(pkg,rule)
                        }
                        for(k in children)palette().put(rename(k),palette().remove(k)?:"#14796C")
                        palette().remove(old)
                    }
                    if(!remove)palette().put(next,hex)
                }
            }
            val dialog=AlertDialog.Builder(this).setTitle("名称与颜色").setView(panel)
                .setPositiveButton("保存"){_,_->update(false)}.setNegativeButton("取消",null)
            if(old.isNotEmpty())dialog.setNeutralButton("删除分类"){_,_->
                AlertDialog.Builder(this).setMessage("关联的应用将回到未分类。").setPositiveButton("删除"){_,_->update(true)}.setNegativeButton("取消",null).show()
            }
            dialog.show()
        }.show()
    }

    private fun manageApps(names:List<String>){
        val entries=names.distinct().sorted()
        val checked=BooleanArray(entries.size)
        val items=entries.map{pkg->displayName(pkg)+" · "+category(pkg,now)+"\n"+pkg+"  "+(rules().optJSONObject(pkg)?.optString("tags")?:"")}.toTypedArray()
        AlertDialog.Builder(this).setTitle("分类与标签").setMultiChoiceItems(items,checked){_,i,on->checked[i]=on}
            .setPositiveButton("编辑选中项"){_,_->editApps(entries.filterIndexed{i,_->checked[i]})}
            .setNeutralButton("全部编辑"){_,_->editApps(entries)}.setNegativeButton("关闭",null).show()
    }
    private fun yearView(){
        val from=day.withDayOfYear(1)
        val totals=LongArray(from.lengthOfYear())
        val next=midnight(from.plusYears(1))
        for(item in work())for(p in item.pieces()){
            var cursor=maxOf(midnight(from),p.start)
            while(cursor<minOf(next,p.end)){
                val date=local(cursor).toLocalDate()
                val until=minOf(p.end,midnight(date.plusDays(1)))
                totals[date.dayOfYear-1]+=until-cursor
                cursor=until
            }
        }
        label("${day.year} 年 · 活跃 ${totals.count{it>0}} 天 · "+duration(totals.sum()),18)
        for(m in 1..12){
            val month=from.withMonth(m)
            val line=box(true);body.addView(line)
            label("%02d".format(m),11,line)
            for(i in 1..31){
                val cell=View(this)
                if(i<=month.lengthOfMonth()){
                    val date=month.withDayOfMonth(i)
                    val value=totals[date.dayOfYear-1]
                    cell.setBackgroundColor(teal);cell.alpha=.08f+.92f*minOf(1f,value/7200000f)
                    cell.contentDescription=date.toString()+" "+duration(value)
                    cell.setOnClickListener{if(date<=today){day=date;span=1;render()}}
                }
                line.addView(cell,LinearLayout.LayoutParams(0,dp(23),1f).apply{setMargins(1,1,1,1)})
            }
        }
    }
    private fun overview(){
        val from=midnight(day);val until=midnight(day.plusDays(1))
        label(day.toString()+"  ·  每日回顾",20)
        label(recap(from,until),18)
        label("每日目标 "+goalFor(day)+" 分钟")
        button("开始专注",active=true){tab=0;render()}
        desktop()
        if(canReadApps()&&!db.optBoolean("trackingOff"))dayData{view->
            screenSummary(view.screen)
            overviewItems(from,until,view.items.filter{included(db,it.title)})
        }else overviewItems(from,until,emptyList())
    }
    private fun overviewItems(from:Long,until:Long,usage:List<Piece>){
        val all=mutableListOf<Piece>()
        if(usage.isNotEmpty()){
            label("手机使用 "+duration(usage.sumOf{it.length}),18)
            usage.groupBy{category(it.title,it.start).substringBefore(" / ")}.forEach{(k,v)->label(k+"  "+duration(v.sumOf{it.length}))}
            all.addAll(usage.map{it.copy(title=displayName(it.title))})
        }
        val notes=db.rows("Notes").filter{it.optString("Day")==day.toString()}
        button("日记 · "+notes.size+" 篇   "+notes.lastOrNull()?.optString("Body").orEmpty().take(40)){tab=3;render()}
        label("合并时间轴 · 最近 100 条",18)
        for(r in model.rounds)for(p in r.pieces()){
            val part=p.clip(from,until)?:continue
            all.add(part.copy(title=(if(r.timer.optBoolean("Rest"))"休息 · " else "专注 · ")+part.title))
        }
        all.sortedByDescending{it.start}.take(100).forEach{label(time(it.start)+"  "+it.title+" · "+duration(it.length))}
    }
    private fun details(pkg:String){
        val start=day.withDayOfYear(1)
        label("正在读取系统可用事件…")
        Thread{
            val events=runCatching{history(midnight(start),minOf(now,midnight(start.plusYears(1)))).filter{it.title==pkg}}.getOrDefault(emptyList())
            val months=LongArray(12);val weekdays=LongArray(7);val slots=LongArray(6)
            val days=mutableSetOf<LocalDate>()
            for(event in events){
                var t=event.start
                while(t<event.end){
                    val date=local(t)
                    val next=minOf(event.end,date.withMinute(0).withSecond(0).withNano(0).plusHours(1).toInstant().toEpochMilli())
                    days.add(date.toLocalDate())
                    months[date.monthValue-1]+=next-t
                    weekdays[date.dayOfWeek.value-1]+=next-t
                    slots[date.hour/4]+=next-t
                    t=next
                }
            }
            runOnUiThread{
                if(!resumed||tab!=4)return@runOnUiThread
                val total=months.sum()
                val report=buildString{
                    append("仅统计安卓仍保留的前台事件\n")
                    append("共 "+duration(total)+" · ${events.size} 次 · ${days.size} 天\n")
                    if(events.isNotEmpty())append("平均 "+duration(total/events.size)+" · 最近 "+time(events.last().end)+"\n")
                    append("\n常用时段\n")
                    slots.forEachIndexed{i,v->append("${i*4}—${i*4+4} 时   "+duration(v)+"\n")}
                    append("\n星期分布\n")
                    weekdays.forEachIndexed{i,v->append("周"+"一二三四五六日"[i]+"  "+duration(v)+"\n")}
                    append("\n月份分布\n")
                    months.forEachIndexed{i,v->append("${i+1} 月   "+duration(v)+"\n")}
                }
                AlertDialog.Builder(this).setTitle(displayName(pkg)+" · "+start.year).setMessage(report)
                    .setPositiveButton("编辑分类"){_,_->editApps(listOf(pkg))}.setNegativeButton("关闭",null).show()
            }
        }.start()
    }

    private fun apps(){
        desktop()
        label("使用情况访问权限由系统管理。仅按需查询设备上的记录，系统可能只保留近期事件。")
        button("打开使用情况访问设置"){runCatching{startActivity(Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS))}.onFailure{toast("请在设置中手动授权")}}
        button(if(db.optBoolean("trackingOff"))"恢复读取使用记录" else "暂停读取与共享应用统计"){change{
            db.put("trackingOff",!db.optBoolean("trackingOff")).put("archiveFrom",now)
            if(db.optBoolean("trackingOff"))db.put("phoneDay",JSONObject())
        }}
        if(db.optBoolean("trackingOff"))return
        val permission=getSystemService(AppOpsManager::class.java).checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS,android.os.Process.myUid(),packageName)
        if(permission!=AppOpsManager.MODE_ALLOWED){label("尚未授权");return}
        val start=midnight(day);val end=minOf(now,midnight(day.plusDays(1)))
        dayData{view->
            screenSummary(view.screen)
            appDetails(start,end,view.items)
        }
    }
    private fun appDetails(start:Long,end:Long,pieces:List<Piece>){
        val config=db.optJSONObject("profiles")?:JSONObject().also{db.put("profiles",it)}
        button(if(db.optBoolean("keepHistory"))"关闭本地历史归档" else "开启本地历史归档（从现在开始）"){
            change{db.put("keepHistory",!db.optBoolean("keepHistory")).put("archiveFrom",now);nextArchive=0}
        }
        val controls=row()
        button("分类管理",controls){categories((pieces.map{it.title}+rules().keys().asSequence().toList()+config.keys().asSequence().toList()).distinct())}
        button("批量归类与标签",controls){manageApps(pieces.map{it.title}+rules().keys().asSequence().toList()+config.keys().asSequence().toList())}
        button(if(db.optBoolean("autoClass",true))"关闭自动分类" else "开启自动分类",controls){change{db.put("autoClass",!db.optBoolean("autoClass",true))}}
        val visible=pieces.filter{included(db,it.title)}
        val sessions=work().filter{it.ms("End")>start&&it.timer.ms("Start")<end}
        val year=day.withDayOfYear(1)
        button("系统年度使用汇总 · "+year.year){
            val token=generation
            val profiles=JSONObject().put("appRules",rules()).put("profiles",config).toString()
            workQueue.execute{
            val state=JSONObject(profiles)
            val manager=getSystemService(UsageStatsManager::class.java)
            val result=runCatching{manager.queryUsageStats(UsageStatsManager.INTERVAL_MONTHLY,midnight(year),minOf(now,midnight(year.plusYears(1))))}.getOrNull().orEmpty()
                .filter{included(state,it.packageName) && it.totalTimeInForeground>0}
                .groupBy{it.packageName}.mapValues{(_,v)->v.sumOf{it.totalTimeInForeground}}
                .entries.sortedByDescending{it.value}
            val lines=result.map{it.key+"    "+duration(it.value)}.joinToString("\n\n")
            handler.post{
            if(token!=generation||!resumed||!canReadApps())return@post
            AlertDialog.Builder(this).setTitle("系统月度汇总 · "+year.year)
                .setMessage("按系统可用月份估算，可能包含边界外时段。\n\n"+lines.ifBlank{"暂无系统数据"})
                .setPositiveButton("关闭",null).show()
            }
            }
        }
        val tasks=db.rows("Tasks").associateBy{it.key}
        val spans=sessions.flatMap{r->
            val allowed=tasks[r.timer.optString("TaskId")]?.optString("Targets").orEmpty()
                .split(',', '，').map{it.trim()}.filter{it.isNotBlank()}.toSet()
            r.pieces().mapNotNull{it.clip(start,end)?.let{p->FocusSpan(p,allowed)}}
        }
        val stats=Coverage().apply{add(spans,visible)}
        fun percent(a:Long,b:Long)=if(b==0L)"—" else (100*a/b).toString()+"%"
        label("专注覆盖 "+percent(stats.observed,stats.total)+" · 目标占比 "+percent(stats.targetMs,stats.configuredMs)+" · 切换 "+stats.switches+" 次")
        val groups=visible.groupBy{it.title}
        label("可见使用 "+duration(visible.sumOf{it.length}),19)
        val classified=visible.filter{category(it.title,it.start)!="未分类"}.sumOf{it.length}
        label("时间归类率 "+percent(classified,visible.sumOf{it.length}))
        visible.groupBy{category(it.title,it.start)}.forEach{(k,v)->
            val line=label(k+"  "+duration(v.sumOf{it.length}))
            line.setTextColor(Color.parseColor(palette().optString(k,"#14796C")))
        }
        label("应用排行 · 点击查看年度明细和分类")
        for((pkg,items) in groups.entries.sortedByDescending{it.value.sumOf{p->p.length}}){
            val inside=stats.byPackage[pkg]?:0L
            button(displayName(pkg)+"  "+category(pkg,items.last().start)+"\n"+duration(items.sumOf{it.length})+" · ${items.size} 次 · 专注内 "+duration(inside)){
                details(pkg)
            }
        }
        label("使用时间轴 · 最近 100 条",18)
        visible.takeLast(100).reversed().forEach{label(time(it.start)+"  "+it.title+" · "+duration(it.length))}
    }
    private fun settings(){
        devicePanel()
        syncPanel()
        val fields=listOf(Triple("goal","每日目标（分钟）",100),Triple("short","短休（分钟）",5),Triple("long","长休（分钟）",15),Triple("every","每几轮长休",4))
        val values=fields.map{(k,s,n)->label(s);field(s,(if(k=="goal")goalFor(today) else db.optInt(k,n)).toString(),true)}
        val auto=CheckBox(this).apply{text="前台自动开始休息";isChecked=db.optBoolean("auto")}
        val notify=CheckBox(this).apply{text="到期通知";isChecked=db.optBoolean("notify",true)}
        val sound=CheckBox(this).apply{text="通知提示音";isChecked=db.optBoolean("sound",true)}
        body.addView(notify);body.addView(sound)
        body.addView(auto)
        button("保存设置",active=true){change{
            fields.forEachIndexed{i,(k,_,n)->db.put(k,values[i].num(n,if(i==0)1440 else if(i==3)20 else 180))}
            db.put("auto",auto.isChecked)
            val goals=db.optJSONObject("goalHistory")?:JSONObject()
            goals.put(today.toString(),obj("Day" to today.toString(),"Minutes" to db.getInt("goal")))
            db.put("goalHistory",goals)
            db.put("rhythm",obj("local" to obj("Short" to db.getInt("short"),"Long" to db.getInt("long"),"Cycle" to db.getInt("every"),"Notify" to notify.isChecked,"Sound" to sound.isChecked,"Auto" to auto.isChecked)))
            db.put("notify",notify.isChecked).put("sound",sound.isChecked)
        }}
        label("Windows 1.5 ↔ Android",19)
        label("明文文件包含已结算轮次、任务及目标进程。仅导入新增记录，同 ID 保留本机内容。请仅选择可信文件。")
        val personal=CheckBox(this).apply{text="导出时包含日记和评分备注"}
        body.addView(personal)
        button("导出 JSON"){write(model.export(personal.isChecked),"json")}
        button("导入 JSON"){startActivityForResult(Intent(Intent.ACTION_OPEN_DOCUMENT).setType("*/*").addCategory(Intent.CATEGORY_OPENABLE),2)}
    }
    private fun write(s:String,ext:String){
        output=s
        startActivityForResult(Intent(Intent.ACTION_CREATE_DOCUMENT).setType(if(ext=="csv")"text/csv" else "application/json")
            .addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_TITLE,"TimeFlow-$day.$ext"),1)
    }
    override fun onActivityResult(request:Int,result:Int,data:Intent?){
        super.onActivityResult(request,result,data)
        if(result!=RESULT_OK)return
        val uri=data?.data?:return
        try{
            if(request==1){
                val content=output?:error("重新导出")
                contentResolver.openOutputStream(uri,"wt")!!.bufferedWriter().use{it.write(content)}
                output=null;toast("已保存")
            }else if(request==2){
                val input=contentResolver.openInputStream(uri)!!.bufferedReader().use{reader->
                    val buf=CharArray(8192);val s=StringBuilder()
                    while(true){val n=reader.read(buf);if(n<0)break;require(s.length+n<=20000000);s.append(buf,0,n)}
                    s.toString()
                }
                val count=model.merge(input)
                save();render();toast("已新增 $count 条")
            }
        }catch(_:Exception){toast("操作失败，请检查文件、大小或权限并重试")}
    }
}
