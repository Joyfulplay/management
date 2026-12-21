package local.timeflow

import kotlin.system.measureNanoTime

fun dailyChecks(){
    val s=ScreenDay(100,500)
    for((at,kind) in listOf(85L to 15,120L to 18,123L to 18,160L to 16,200L to 15,205L to 15,220L to 18,350L to 26,370L to 15,500L to 16))s.event(at,kind)
    s.finish()
    check(!s.partial&&s.interactiveMs==340L&&s.wakes==2&&s.dismissals==2)
    val incomplete=ScreenDay(100,200)
    incomplete.event(150,16)
    check(incomplete.finish().partial&&incomplete.interactiveMs==0L)
    check(!ScreenDay(100,200).finish().seen)
    val small=Coverage().apply{
        add(listOf(FocusSpan(Piece(0,60,"a"),setOf("A")),FocusSpan(Piece(45,100,"b"),emptySet())),
            listOf(Piece(0,30,"A"),Piece(30,70,"B"),Piece(80,100,"A")))
    }
    check(small.switches==1&&small.total==100L&&small.observed==90L&&small.targetMs==30L&&small.configuredMs==60L)
    val events=List(10000){Piece(10L*it,10L*it+9,"app"+it%13)}
    val spans=List(400){FocusSpan(Piece(250L*it+13,250L*it+187,"focus"),setOf("app0"))}
    fun reference():Long{
        var total=0L
        for((p,_) in spans)for(a in events)total+=a.clip(p.start,p.end)?.length?:0L
        return total
    }
    fun indexed():Long=Coverage().apply{add(spans,events)}.observed
    val expected=reference()
    check(indexed()==expected)
    fun mid(calc:()->Long)=List(5){measureNanoTime{check(calc()==expected)}}.sorted()[2]/1000000.0
    println("PASS screen transitions, cross-day, missing events, overlap, coverage")
    println("JVM median in ms / 10000 events, 400 spans: reference="+mid(::reference)+", indexed="+mid(::indexed))
}
