using System.Text;
using System.Text.Json;
namespace TimeFlow.Core;

public record Review(string Id,int Stars,string Text);
public record Bundle(int Version,Round[] Rounds,WorkItem[] Tasks,Note[] Notes,Review[] Reviews);
public sealed class Exchange(Store db)
{
    public string Export(bool personal)=>JsonSerializer.Serialize(new Bundle(1,db.Read<Round>("round").Where(x=>x.Timer.Minutes>0).ToArray(),
        db.Read<WorkItem>("task").ToArray(),personal?db.Read<Note>("diary").ToArray():[],
        personal?db.Read<Review>("review").ToArray():[]));

    static bool Valid(string id)=>Guid.TryParseExact(id,"D",out _);
    internal static void Check(Round r)
    {
        var s=r.Timer;
        if(!Valid(s.Id)||s.Title==null||s.Title.Length>5000||s.Start.Year<1970||r.End.Year>2100||r.End<s.Start||
            r.End-s.Start>TimeSpan.FromDays(366)||s.Minutes is <1 or >180||s.Held!=null||
            s.Extra is <0 or >1440||s.Due<r.End||r.Completed&&r.End!=s.Due||
            r.Skipped&&(!s.Rest||r.End!=s.Start))throw new InvalidDataException();
        var cursor=s.Start;
        foreach(var p in s.Pauses??[]){
            if(p.Start<cursor||p.End<p.Start||p.End>r.End)throw new InvalidDataException();
            cursor=p.End;
        }
        if((s.Events??[]).Any(e=>e.At<s.Start||e.At>r.End||e.Reason==null))throw new InvalidDataException();
    }
    public int Import(string json)
    {
        var b=JsonSerializer.Deserialize<Bundle>(json)??throw new InvalidDataException();
        if(b.Version!=1)throw new InvalidDataException();
        var focus=new Focus(db);
        var ids=db.Read<Round>("round").Select(x=>x.Timer.Id).ToHashSet();
        var tasks=db.Read<WorkItem>("task").Select(x=>x.Id).ToHashSet();
        var notes=db.Read<Note>("diary").Select(x=>x.Id).ToHashSet();
        var reviews=db.Read<Review>("review").Select(x=>x.Id).ToHashSet();
        int count=0;
        db.Atomic(()=>{
            foreach(var r in b.Rounds)
            {
                Check(r);
                if(r.Timer.Id!=focus.Current?.Id&&ids.Add(r.Timer.Id)){focus.Record(r);count++;}
            }
            foreach(var t in b.Tasks)
            {
                if(!Valid(t.Id)||t.Title==null||t.Project==null||t.Targets==null||t.Count is <1 or >99||t.Minutes is <1 or >180)throw new InvalidDataException();
                if(tasks.Add(t.Id)){db.Save("task",t.Id,DateOnly.MinValue,t,false);count++;}
            }
            foreach(var n in b.Notes)
            {
                if(!Valid(n.Id)||n.Body==null||n.Day.Year is <1970 or >2100)throw new InvalidDataException();
                if(notes.Add(n.Id)){new Diary(db).Save(n);count++;}
            }
            foreach(var v in b.Reviews)
            {
                if(!Valid(v.Id)||v.Stars is <1 or >5||v.Text==null)throw new InvalidDataException();
                if(reviews.Add(v.Id)){db.Save("review",v.Id,DateOnly.MinValue,v,false);count++;}
            }
        });
        return count;
    }
    static string Field(string value)
    {
        if(value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@')value="'"+value;
        return "\""+value.Replace("\"","\"\"")+"\"";
    }
    public static string Csv(IEnumerable<Round> rounds)
    {
        var s=new StringBuilder("开始,结束,标题,计划分钟,净秒数,结果,打断次数,延长分钟\r\n");
        foreach(var r in rounds)
            s.AppendLine($"{r.Timer.Start:O},{r.End:O},{Field(r.Timer.Title)},{r.Timer.Minutes},{(long)r.Seconds},{(r.Completed?"完成":"提前结束")},{r.Timer.Events?.Length??0},{r.Timer.Extra}");
        return s.ToString();
    }
}


