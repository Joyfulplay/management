namespace TimeFlow.Core;

public record Note(string Id,DateOnly Day,string Body,DateTimeOffset Edited);
public sealed class Diary(Store db)
{
    public List<Note> On(DateOnly day)=>db.Read<Note>("diary",day);
    public void Save(Note note)=>db.Save("diary",note.Id,note.Day,note);
}

public record Interval(string Id,string Title,DateTimeOffset Start,DateTimeOffset End)
{
    public double Seconds=>Math.Max(0,(End-Start).TotalSeconds);
}
public class History(Store db,string module)
{
    public List<Interval> On(DateOnly day)=>db.Read<Interval>(module,day).OrderByDescending(x=>x.Start).ToList();
    public void Record(Interval entry)
    {
        var start=entry.Start;
        while(start<entry.End)
        {
            var day=DateOnly.FromDateTime(start.LocalDateTime);
            DateTimeOffset midnight=start.LocalDateTime.Date.AddDays(1);
            var end=entry.End<midnight?entry.End:midnight;
            var part=entry with {Start=start,End=end};
            db.Save(module,entry.Id+day.ToString("O"),day,part);
            start=end;
        }
    }
}
public record Session(string Id,string Title,DateTimeOffset Start,DateTimeOffset Due);
public sealed class Focus(Store db)
{
    public History Log {get;}=new(db,"focus");
    public Session? Current {get;private set;}=db.Read<Session?>("clock").FirstOrDefault();
    void Update(Session? session)
    {
        db.Save("clock","current",DateOnly.MinValue,session,false);
        Current=session;
    }
    public void Start(string title,int minutes,DateTimeOffset now)
    {
        if(Current!=null || minutes<1)throw new InvalidOperationException();
        Update(new(Guid.NewGuid().ToString(),title,now,now.AddMinutes(minutes)));
    }
    public void Extend(){if(Current is {} s)Update(s with {Due=s.Due.AddMinutes(5)});}
    public void Finish(DateTimeOffset now)
    {
        if(Current is not {} s)return;
        Log.Record(new(s.Id,s.Title,s.Start,now<s.Due?now:s.Due));
        Update(null);
    }
}
