using System.Text.Json;
namespace TimeFlow.Core;

public record ScreenSummary(long InteractiveMs,int Wakes,int Dismissals,bool Partial);
public record UsageDay(string Day,Dictionary<string,long> Apps,ScreenSummary? Screen=null);
public record Delta(Dictionary<string,long> Index,Dictionary<string,JsonElement> Rows);
public sealed partial class Store
{
    // Only explicitly shared modules participate. A local edit increments rev,
    // automatically superseding the saved timestamp of an imported revision.
    public Delta Snapshot(Dictionary<string,long>? peer=null)
    {
        using var cmd=db.CreateCommand();
        cmd.CommandText="""
            SELECT r.module,r.id,r.body,coalesce(l.stamp,2*r.modified)
            FROM records r LEFT JOIN lan_versions l
              ON r.module=l.module AND r.id=l.id AND r.rev=l.rev
            WHERE r.module IN ('task','round','diary','review','goal','rhythm','desktopDay','phoneDay')
            """;
        using var reader=cmd.ExecuteReader();
        var d=new Delta(new(),new());
        while(reader.Read())
        {
            string key=reader.GetString(0)+"/"+reader.GetString(1);
            if(key.StartsWith("desktopDay/") && DateOnly.ParseExact(reader.GetString(1),"yyyy-MM-dd")<DateOnly.FromDateTime(DateTime.Today).AddDays(-6))continue;
            long stamp=reader.GetInt64(3);
            d.Index[key]=stamp;
            if(!key.StartsWith("phoneDay/") && peer!=null && stamp>peer.GetValueOrDefault(key))
                d.Rows[key]=JsonSerializer.Deserialize<JsonElement>(reader.GetString(2));
        }
        return d;
    }
    public int Accept(Delta delta)
    {
        var previous=Snapshot().Index;
        int changed=0;
        var timer=new Focus(this);
        Atomic(()=>{
            foreach(var (key,body) in delta.Rows)
            {
                var stamp=delta.Index[key];
                if(stamp<=previous.GetValueOrDefault(key))continue;
                if(stamp/2>DateTimeOffset.UtcNow.AddDays(2).ToUnixTimeMilliseconds())throw new InvalidDataException();
                var parts=key.Split('/');
                if(parts.Length!=2)throw new InvalidDataException();
                var module=parts[0];var id=parts[1];
                void Require(bool ok){if(!ok)throw new InvalidDataException();}
                if(module is "task" or "round" or "review" or "diary")Require(Guid.TryParseExact(id,"D",out _));
                switch(module)
                {
                    case "round":
                        var r=body.Deserialize<Round>()!;
                        Exchange.Check(r);
                        Require(id==r.Timer.Id);
                        if(timer.Current?.Id==id)continue;
                        // Finalized sessions are immutable. Never append their segments twice.
                        if(!previous.ContainsKey(key))timer.Record(r);
                        break;
                    case "task":
                        var t=body.Deserialize<WorkItem>()!;
                        Require(id==t.Id&&t.Title!=null&&t.Project!=null&&t.Targets!=null&&t.Minutes is >=1 and <=180&&t.Count is >=1 and <=99);
                        Save(module,id,DateOnly.MinValue,t,false);
                        break;
                    case "review":
                        var v=body.Deserialize<Review>()!;
                        Require(id==v.Id&&v.Text!=null&&v.Stars is >=1 and <=5);
                        Save(module,id,DateOnly.MinValue,v,false);
                        break;
                    case "diary":
                        var n=body.Deserialize<Note>()!;
                        Require(n.Id==id&&n.Body!=null&&n.Day.Year is >=1970 and <=2100);
                        if(previous.ContainsKey(key)){
                            var old=Read<Note>("diary").First(x=>x.Id==id);
                            if(old.Body!=n.Body)Save("noteHistory",id+"-"+previous[key],old.Day,old,false);
                        }
                        Save(module,id,n.Day,n,false);
                        break;
                    case "goal":
                        var g=body.Deserialize<Goal>()!;
                        Require(id==g.Day.ToString("O")&&g.Minutes is >=1 and <=1440);
                        Save(module,id,g.Day,g,false);
                        break;
                    case "rhythm":
                        var p=body.Deserialize<Rhythm>()!;
                        Require(id=="local"&&p.Cycle is >=1 and <=20&&p.Short is >=1 and <=180&&p.Long is >=1 and <=180);
                        timer.Configure(p);
                        break;
                    case "phoneDay":
                        var day=body.Deserialize<UsageDay>()!;
                        Require(id==day.Day&&day.Apps.Values.All(x=>x is >=0 and <=172800000));
                        if(day.Screen is {} screen)Require(screen.InteractiveMs is >=0 and <=100800000&&screen.Wakes>=0&&screen.Dismissals>=0);
                        Save(module,id,DateOnly.ParseExact(id,"yyyy-MM-dd"),day,false);
                        break;
                    default:throw new InvalidDataException();
                }
                using var c=db.CreateCommand();
                c.Transaction=active;
                c.CommandText="""
                    INSERT OR REPLACE INTO lan_versions(module,id,rev,stamp)
                    SELECT module,id,rev,$stamp FROM records WHERE module=$module AND id=$id
                    """;
                c.Parameters.AddWithValue("$module",module);
                c.Parameters.AddWithValue("$id",id);
                c.Parameters.AddWithValue("$stamp",stamp);
                c.ExecuteNonQuery();
                changed++;
            }
        });
        return changed;
    }
}
