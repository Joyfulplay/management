package local.timeflow
import org.json.JSONObject
import java.io.File
fun main(){
    val m=Model(JSONObject())
    val source=File("out/bridge/windows.json").readText()
    check(m.merge(source)==1&&m.merge(source)==0&&m.rounds.single().net()==1500000L)
    val at=1769000000000L
    m.start("安卓测试",25,at)
    m.toggle(at+600000)
    val resumed=Model(JSONObject(m.db.toString()))
    resumed.toggle(at+900000)
    resumed.finish(at+1800000)
    resumed.breakTime(at+1800000,true)
    check(resumed.rounds[1].net()==1500000L&&resumed.rounds[2].optBoolean("Skipped"))
    File("out/bridge/android.json").writeText(resumed.export(true))
    println("PASS Windows to Android, duplicate, restore, breaks")
}
