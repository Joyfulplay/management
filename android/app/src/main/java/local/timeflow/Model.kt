package local.timeflow

import org.json.JSONArray
import org.json.JSONObject
import java.time.*
import java.util.UUID
import kotlin.math.*

fun obj(vararg pairs:Pair<String,Any?>)=JSONObject().apply {
    for((key,value) in pairs) put(key,value?:JSONObject.NULL)
}
fun JSONObject.rows(key:String):List<JSONObject>{
    val a=optJSONArray(key)?:return emptyList()
    return List(a.length()){a.getJSONObject(it)}
}
fun JSONObject.add(key:String,value:JSONObject){
    val a=optJSONArray(key)?:JSONArray().also{put(key,it)}
    a.put(value)
}
fun uid()=UUID.randomUUID().toString()
fun stamp(at:Long)=Instant.ofEpochMilli(at).toString()
fun JSONObject.ms(key:String)=OffsetDateTime.parse(getString(key)).toInstant().toEpochMilli()
fun local(at:Long)=Instant.ofEpochMilli(at).atZone(ZoneId.systemDefault())
fun midnight(day:LocalDate)=day.atStartOfDay(ZoneId.systemDefault()).toInstant().toEpochMilli()
fun duration(t:Long)=if(t<60000)"${t/1000} 秒" else if(t<3600000)"${t/60000} 分钟" else "${t/3600000} 时 ${t/60000%60} 分"
val JSONObject.timer:JSONObject get()=getJSONObject("Timer")
val JSONObject.key:String get()=(optJSONObject("Timer")?:this).getString("Id")
val modules=listOf("Rounds","Tasks","Notes","Reviews")
data class Piece(val start:Long,val end:Long,val title:String){
    val length get()=end-start
    fun clip(a:Long,b:Long):Piece?=copy(start=max(start,a),end=min(end,b)).takeIf{it.end>it.start}
}
fun JSONObject.pieces():List<Piece>{
    val t=timer
    val title=t.getString("Title")
    val list=mutableListOf<Piece>()
    var cursor=t.ms("Start")
    for(p in t.rows("Pauses")){
        require(p.ms("Start")>=cursor&&p.ms("End")>=p.ms("Start"))
        list.add(Piece(cursor,p.ms("Start"),title))
        cursor=p.ms("End")
    }
    require(cursor<=ms("End"))
    list.add(Piece(cursor,ms("End"),title))
    return list.filter{it.length>0}
}
fun JSONObject.net()=pieces().sumOf{it.length}

class Model(val db:JSONObject){
    val current get()=db.optJSONObject("clock")
    val rounds get()=db.rows("Rounds")
    val cycle get()=db.optInt("cycle")
    val longRest get()=cycle>=db.optInt("every",4)
    val restLength get()=if(longRest)db.optInt("long",15) else db.optInt("short",5)
    fun start(title:String,n:Int,at:Long,task:String?=null,rest:Boolean=false){
        require(current==null&&n in 1..180)
        if(!rest && db.optBoolean("offer"))breakTime(at,true)
        db.put("clock",obj("Id" to uid(),"Title" to title.ifBlank{"专注"},"Minutes" to n,"Start" to stamp(at),
            "Due" to stamp(at+n*60000L),"TaskId" to task,"Rest" to rest,"Extra" to 0,"Held" to null))
    }
    fun breakTime(at:Long,skip:Boolean){
        if(!db.optBoolean("offer")||current!=null)return
        start(if(longRest)"长休息" else "短休息",restLength,at,rest=true)
        if(longRest)db.put("cycle",0)
        db.put("offer",false)
        if(skip)finish(at,true)
    }
    fun toggle(now:Long){
        val t=current?:return
        if(t.isNull("Held")){
            if(now<t.ms("Due"))t.put("Held",stamp(now))
        }else{
            val held=t.ms("Held")
            if(now<held)return
            t.add("Pauses",obj("Start" to stamp(held),"End" to stamp(now)))
            t.put("Due",stamp(t.ms("Due")+now-held)).put("Held",JSONObject.NULL)
        }
    }
    fun finish(at:Long,skip:Boolean=false){
        val t=current?:return
        if(!t.isNull("Held"))toggle(at)
        val due=t.ms("Due")
        val done=at>=due
        db.add("Rounds",obj("Timer" to t,"End" to stamp(min(at,due)),"Completed" to done,"Skipped" to skip))
        db.remove("clock")
        if(done&&!t.getBoolean("Rest")){
            db.put("cycle",cycle+1).put("offer",true)
            if(db.optBoolean("auto")&&at-due<3000)breakTime(at,false)
        }
    }
    fun export(personal:Boolean):String{
        val result=obj("Version" to 1)
        for(k in modules)result.put(k,if(personal||k=="Rounds"||k=="Tasks") db.optJSONArray(k)?:JSONArray() else JSONArray())
        return result.toString()
    }
    fun merge(data:String):Int{
        val incoming=JSONObject(data)
        require(incoming.getInt("Version")==1)
        val pending=mutableListOf<Pair<String,JSONObject>>()
        for(k in modules){
            incoming.getJSONArray(k)
            val ids=db.rows(k).map{it.key}.toMutableSet()
            for(r in incoming.rows(k)){
                require(UUID.fromString(r.key).toString()==r.key.lowercase())
                when(k){
                    "Rounds"->{
                        val s=r.timer
                        require(s.getInt("Minutes") in 1..180 && s.ms("Due")>=r.ms("End") && s.isNull("Held"))
                        require(local(s.ms("Start")).year>=1970 && local(r.ms("End")).year<=2100 && r.ms("End")-s.ms("Start") in 0..31622400000L)
                        s.getBoolean("Rest");r.getBoolean("Completed");r.net()
                        s.rows("Events").forEach{it.ms("At");it.getString("Reason")}
                    }
                    "Tasks"->{require(r.getInt("Minutes") in 1..180 && r.getInt("Count") in 1..99);r.getString("Title")}
                    "Reviews"->require(r.getInt("Stars") in 1..5)
                    "Notes"->{LocalDate.parse(r.getString("Day"));r.getString("Body");r.ms("Edited")}
                }
                if(ids.add(r.key))pending.add(k to r)
            }
        }
        for((k,v) in pending)db.add(k,v)
        return pending.size
    }
}
