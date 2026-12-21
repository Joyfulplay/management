package local.timeflow
import org.json.*
import java.time.LocalDate
fun main(){
    dailyChecks()
    val code=readLine()!!
    val db=JSONObject()
    val model=Model(db)
    val at=System.currentTimeMillis()-3600000
    model.start("电话测试",25,at)
    model.finish(at+1500000)
    val task=obj("Id" to uid(),"Title" to "计划","Project" to "周报","Count" to 2,"Minutes" to 25,"Targets" to "","Done" to false)
    db.add("Tasks",task)
    val today=LocalDate.now().toString()
    task.put("Today",today)
    db.put("phoneDay",obj(today to obj("Day" to today,"Apps" to obj("app" to 3000),
        "Screen" to obj("InteractiveMs" to 3900,"Wakes" to 3,"Dismissals" to 2,"Partial" to false))))
    val replica=Replica(db)
    fun sync(key:String=code)=Lan.sync("127.0.0.1",key,replica.snapshot(),true)
    check(runCatching{sync("0".repeat(32))}.isFailure)
    check(replica.apply(sync())==4)
    check(db.rows("Tasks").single{it.optString("Title")=="电脑计划"}.getString("Today")==today)
    check(db.rows("Notes").single().getString("Body")=="来自电脑")
    check(db.optInt("every")==6)
    val note=db.rows("Notes").first()
    note.put("Body","手机修改").put("Edited",stamp(System.currentTimeMillis()+5))
    task.put("Done",true)
    val update=sync()
    check(update.getInt("Sent")==2)
    replica.apply(update)
    val again=sync()
    check(again.getInt("Sent")==0)
    check(replica.apply(again)==0)
    println("PASS LAN wrong key, both directions, edits and no-op")
}
