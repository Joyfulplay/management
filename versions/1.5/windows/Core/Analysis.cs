namespace TimeFlow.Core;

public record WorkItem(string Id,string Title,string Project,int Minutes,int Count,string Targets,bool Done=false,DateOnly? Today=null);
public record Goal(DateOnly Day,int Minutes);
public sealed class Analysis
{
    public double[,] Hours {get;}=new double[7,24];
    public Dictionary<string,double> Apps {get;}=new(StringComparer.OrdinalIgnoreCase);
    public double Total,Target,Configured;
    public int Switches;
    public Analysis(IEnumerable<Interval> focus,IEnumerable<Interval> activity,Dictionary<string,string[]> targets)
    {
        var apps=activity.OrderBy(a=>a.Start).ToArray();
        int i=0;
        DateTimeOffset until=DateTimeOffset.MinValue;
        foreach(var piece in focus.OrderBy(x=>x.Start))
        {
            var start=piece.Start>until?piece.Start:until;
            if(start>=piece.End)continue;
            until=piece.End;
            Total+=(until-start).TotalSeconds;
            for(var time=start;time<until;)
            {
                var local=time.LocalDateTime;
                var next=time.AddHours(1)-local.TimeOfDay+TimeSpan.FromHours(local.Hour);
                if(next>until)next=until;
                Hours[((int)local.DayOfWeek+6)%7,local.Hour]+=(next-time).TotalSeconds;
                time=next;
            }
            var allowed=targets.GetValueOrDefault(piece.Id.Split('_')[0])??[];
            while(i<apps.Length&&apps[i].End<=start)i++;
            string? last=null;
            var end=DateTimeOffset.MinValue;
            for(int j=i;j<apps.Length&&apps[j].Start<until;j++)
            {
                var a=apps[j];
                var left=a.Start>start?a.Start:start;
                var right=a.End<until?a.End:until;
                if(j+1<apps.Length && apps[j+1].Start<right)right=apps[j+1].Start;
                if(right<=left)continue;
                if(last!=null&&left==end&&!String.Equals(last,a.Title,StringComparison.OrdinalIgnoreCase))Switches++;
                last=a.Title;end=right;
                var seconds=(right-left).TotalSeconds;
                Apps[a.Title]=Apps.GetValueOrDefault(a.Title)+seconds;
                if(allowed.Length>0)Configured+=seconds;
                if(allowed.Contains(a.Title,StringComparer.OrdinalIgnoreCase))Target+=seconds;
            }
        }
    }
}
