package local.timeflow

/** Counts explicit interactive transitions and keyguard dismissals, not biometric unlocks. */
class ScreenDay(private val from:Long,private val until:Long){
    var interactiveMs=0L; private set
    var wakes=0; private set
    var dismissals=0; private set
    var partial=false; private set
    var seen=false; private set
    private var since:Long?=null
    private var known=false
    private var hidden:Boolean?=null
    fun event(at:Long,kind:Int){
        if(at>=until)return
        when(kind){
            15->{
                if(since==null&&at>=from)wakes++
                if(!known&&at>from)partial=true
                if(since==null)since=maxOf(from,at)
                known=true
                if(at>=from)seen=true
            }
            16,26,27->{
                if(at>=from){
                    if(!known)partial=true
                    seen=true
                    since?.let{interactiveMs+=maxOf(0L,at-it)}
                }
                known=true;since=null;hidden=false
            }
            17->hidden=false
            18->{if(at>=from&&hidden!=true)dismissals++;hidden=true}
        }
    }
    fun finish():ScreenDay{
        since?.let{interactiveMs+=maxOf(0L,until-it);seen=true}
        since=null
        return this
    }
}

data class FocusSpan(val part:Piece,val targets:Set<String>)
class Coverage {
    var targetMs=0L
    var configuredMs=0L
    var observed=0L
    var switches=0
    var total=0L
    val byPackage=mutableMapOf<String,Long>()
    fun add(spans:List<FocusSpan>,apps:List<Piece>){
        val ordered=apps.sortedBy{it.start}
        var cursor=0
        var until=Long.MIN_VALUE
        for((piece,allowed) in spans.sortedBy{it.part.start}){
            val left=maxOf(until,piece.start)
            if(left>=piece.end)continue
            until=piece.end
            total+=until-left
            while(cursor<ordered.size&&ordered[cursor].end<=left)cursor++
            var j=cursor
            var last:Piece?=null
            while(j<ordered.size&&ordered[j].start<until){
                val app=ordered[j++]
                val p=app.clip(left,until)?:continue
                if(last!=null&&last.end==p.start&&last.title!=p.title)switches++
                last=p
                observed+=p.length
                if(allowed.isNotEmpty())configuredMs+=p.length
                if(p.title in allowed)targetMs+=p.length
                byPackage[p.title]=(byPackage[p.title]?:0)+p.length
            }
        }
    }
}
