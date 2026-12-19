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

