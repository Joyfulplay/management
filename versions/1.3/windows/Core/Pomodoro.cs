namespace TimeFlow.Core;

public record Pause(DateTimeOffset Start,DateTimeOffset End);
public record Distraction(DateTimeOffset At,string Reason);
public record Rhythm(int Short=5,int Long=15,int Cycle=4,bool Notify=true,bool Sound=true,bool Auto=false);
public record Session(string Id,string Title,DateTimeOffset Start,DateTimeOffset Due,
    int Minutes=0,bool Rest=false,DateTimeOffset? Held=null,Pause[]? Pauses=null,
    Distraction[]? Events=null,int Extra=0,string? TaskId=null)
{
    public IEnumerable<Interval> Pieces(DateTimeOffset end)
    {
        var cursor=Start;
        int i=0;
        foreach(var pause in Pauses??[])
        {
            if(cursor<pause.Start)yield return new(Id+"_"+i++,Title,cursor,pause.Start);
            cursor=pause.End;
        }
        if(cursor<end)yield return new(Id+"_"+i,Title,cursor,end);
    }
}
public record Round(Session Timer,DateTimeOffset End,bool Completed,bool Skipped=false)
{
    public double Seconds=>Timer.Pieces(End).Sum(x=>x.Seconds);
}
public record CycleState(int Count=0,bool Offer=false);
public sealed class Focus(Store db)
{
    public History Log {get;}=new(db,"focus");
    public History Breaks {get;}=new(db,"rest");
    public Session? Current {get;private set;}=db.Read<Session?>("clock").FirstOrDefault();
    public Rhythm Plan {get;private set;}=db.Read<Rhythm>("rhythm").FirstOrDefault()??new();
    public CycleState Cycle {get;private set;}=db.Read<CycleState>("cycle").FirstOrDefault()??new();
    public bool Long=>Cycle.Count>=Plan.Cycle;
    public int RestMinutes=>Long?Plan.Long:Plan.Short;
    public void Configure(Rhythm plan)
    {
        if(plan.Short<1||plan.Long<1||plan.Cycle<1)throw new ArgumentOutOfRangeException();
        db.Save("rhythm","local",DateOnly.MinValue,plan,false);
        Plan=plan;
    }
    void Update(Session? session,CycleState cycle,Round? result=null)
    {
        db.Atomic(()=>{
            if(result!=null)Record(result);
            db.Save("clock","current",DateOnly.MinValue,session,false);
            db.Save("cycle","local",DateOnly.MinValue,cycle,false);
        });
        Current=session;
        Cycle=cycle;
    }
    internal void Record(Round r)
    {
        db.Save("round",r.Timer.Id,DateOnly.FromDateTime(r.End.LocalDateTime),r,false);
        foreach(var piece in r.Timer.Pieces(r.End))
            (r.Timer.Rest?Breaks:Log).Record(piece);
    }
    public void Start(string title,int minutes,DateTimeOffset now,string? taskId=null)
    {
        if(Current!=null || minutes is <1 or >180)throw new InvalidOperationException();
        if(Cycle.Offer)Rest(now,true);
        Update(new(Guid.NewGuid().ToString(),title,now,now.AddMinutes(minutes),minutes,TaskId:taskId),Cycle);
    }
    public void Rest(DateTimeOffset now,bool skip=false)
    {
        if(Current!=null||!Cycle.Offer)return;
        var s=new Session(Guid.NewGuid().ToString(),Long?"长休息":"短休息",now,now.AddMinutes(RestMinutes),RestMinutes,true);
        Update(skip?null:s,new(Long?0:Cycle.Count),skip?new(s,now,false,true):null);
    }
    public void Extend(){if(Current is {} s)Update(s with {Due=s.Due.AddMinutes(5),Extra=s.Extra+5},Cycle);}
    public void Interrupt(DateTimeOffset now,string reason)
    {
        if(Current is {Rest:false,Held:null} s && now<s.Due)
            Update(s with {Events=[..s.Events??[],new(now,reason)]},Cycle);
    }
    public void Toggle(DateTimeOffset now)
    {
        if(Current is not {} s)return;
        if(s.Held is {} held && now>=held)
            Update(s with {Held=null,Due=s.Due+(now-held),Pauses=[..s.Pauses??[],new(held,now)]},Cycle);
        else if(s.Held==null && now<s.Due)Update(s with {Held=now},Cycle);
    }
    public void Finish(DateTimeOffset now)
    {
        if(Current?.Held!=null)Toggle(now);
        if(Current is not {} s)return;
        var done=now>=s.Due;
        var end=done?s.Due:now;
        var result=new Round(s,end,done);
        var next=done&&!s.Rest?new CycleState(Cycle.Count+1,true):Cycle;
        Update(null,next,result);
        if(next.Offer && Plan.Auto && now-end<TimeSpan.FromSeconds(3))Rest(now);
    }
}
public record Summary(double Seconds,Round[] Work,Round[] Rest)
{
    public int Done=>Work.Count(x=>x.Completed);
    public string Rate=>Work.Length==0?"—":((double)Done/Work.Length).ToString("P0");
    public static Summary Read(Store db,DateOnly from,DateOnly to)
    {
        var rounds=db.Range<Round>("round",from,to);
        return new(db.Range<Interval>("focus",from,to).Sum(x=>x.Seconds),
            rounds.Where(x=>!x.Timer.Rest && x.Timer.Minutes>0).ToArray(),
            rounds.Where(x=>x.Timer.Rest).ToArray());
    }
}
