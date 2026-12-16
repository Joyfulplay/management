namespace TimeFlow.Core;

public sealed class ActivitySampler(History history,Catalog catalog)
{
    Interval? active;
    public void Stop()=>active=null;
    public void Observe(string process,DateTimeOffset now)
    {
        var app=catalog.Get(process);
        if(app.Policy==Recording.Blocked) { Stop(); return; }
        if(active!=null && now>=active.End && now-active.End<TimeSpan.FromSeconds(20)
            && catalog.Get(active.Title).Policy!=Recording.Blocked)
        {
            active=active with {End=now};
            history.Record(active);
            if(app.Process==active.Title)return;
        }
        active=new(Guid.NewGuid().ToString(),app.Process,now,now);
    }
}
