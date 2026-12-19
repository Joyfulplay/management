using TimeFlow.Core;
var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".db");
var day=new DateOnly(2026,1,5);
DateTimeOffset start=day.ToDateTime(new TimeOnly(23,50));
var note=new Note("id",day,"第一篇",start);
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
try
{
    using(var db=new Store(path))
    {
        new Diary(db).Save(note);
        new Focus(db).Start("测试",25,start);
    }
    using var reopened=new Store(path);
    var diary=new Diary(reopened);
    Check(diary.On(day).Single()==note,"diary persistence");
    var focus=new Focus(reopened);
    Check(focus.Current!.Due==start.AddMinutes(25),"recover running timer");
    focus.Extend();
    focus.Finish(start.AddHours(1));
    Check(focus.Log.On(day).Single().Seconds==600 && focus.Log.On(day.AddDays(1)).Single().Seconds==1200,"split midnight and cap duration");
    Check(new Focus(reopened).Current==null,"finished state");
    using var timerStore=new Store(":memory:");
    var timer=new Focus(timerStore);
    timer.Start("跨日",25,start);
    timer.Interrupt(start.AddMinutes(1),"消息");
    timer.Toggle(start.AddMinutes(10));
    timer=new Focus(timerStore);
    timer.Toggle(start.AddMinutes(15));
    timer.Finish(start.AddMinutes(30));
    timer.Finish(start.AddMinutes(31));
    var summary=Summary.Read(timerStore,day.AddDays(1),day.AddDays(1));
    Check(summary.Seconds==900 && summary.Done==1 && summary.Work.Single().Timer.Events!.Length==1,"pause, resume, event and midnight");
    timer.Rest(start.AddMinutes(31),true);
    timer.Start("early",15,start.AddMinutes(32));
    timer.Finish(start.AddMinutes(34));
    var both=Summary.Read(timerStore,day,day.AddDays(1));
    Check(both.Seconds==1620 && both.Work.Length==2 && both.Rest.Single().Skipped,"skipped rest and early finish");
    var analysis=new Analysis([new("a_0","study",start,start.AddMinutes(20))],
        [new("1","Code",start,start.AddMinutes(10)),new("2","Edge",start.AddMinutes(10),start.AddMinutes(15))],
        new(){{"a",["Code"]}});
    Check(analysis.Total==1200&&analysis.Target==600&&analysis.Configured==900&&analysis.Switches==1&&analysis.Hours[0,23]==600&&analysis.Hours[1,0]==600,"heatmap and app coverage");
    using var peer=new Store(":memory:");
    var payload=new Exchange(timerStore).Export(false);
    var exchange=new Exchange(peer);
    Check(exchange.Import(payload)==3&&exchange.Import(payload)==0&&Summary.Read(peer,day,day.AddDays(1)).Seconds==1620,"transfer and deduplication");
    Check(Exchange.Csv(both.Work).Contains("跨日"),"CSV unicode");
    using var sample=new Store(":memory:");
    var history=new History(sample,"activity");
    DateTimeOffset midnight=new DateTime(2026,2,1);
    history.Record(new("overnight","Code",midnight.AddMinutes(-10),midnight.AddMinutes(10)));
    history.Record(new("return","CODE",midnight.AddHours(11.5),midnight.AddHours(12.5)));
    history.Record(new("other","Edge",midnight.AddHours(10),midnight.AddHours(11)));
    history.Record(new("previous","Code",midnight.AddMonths(-2),midnight.AddMonths(-2).AddHours(1)));
    var profiles=new Catalog(sample);
    var feb=new DateOnly(2026,2,1);
    var report=profiles.Annual(feb).First();
    Check(report.App.Process.Equals("Code",StringComparison.OrdinalIgnoreCase) && report.Count==2 &&
        report.Days==2 && report.Seconds==4800 && report.Last==midnight.AddHours(12.5),"annual sessions and active days");
    Check(report.Months[0]==600 && report.Months[1]==4200 && report.Weekdays[5]==600 &&
        report.Weekdays[6]==4200 && report.Periods.SequenceEqual(new double[]{600,0,1800,1800,0,600}),"split month, weekday and time slots");
    Check(profiles.Annual(feb.AddDays(-1)).Single().Seconds==600 && profiles.Annual(new(2024,12,31)).Count==0 &&
        profiles.Summary(new(2026,1,1)).Sum(x=>x.Count)==3,"year boundaries and midnight deduplication");
    profiles.Edit(["Code"],p=>p with {Policy=Recording.Excluded});
    profiles.Edit(["Edge"],p=>p with {Policy=Recording.Blocked});
    Check(profiles.Annual(feb).Count==0,"annual policy filters");
    var fake=new Fake();
    try{await reopened.PushAsync(fake,default);}catch(IOException){}
    fake.Fail=false;
    fake.BeforeAck=()=>diary.Save(note with {Body="版本二"});
    await reopened.PushAsync(fake,default);
    Check(fake.Batch.Count==3 && fake.Batch.All(x=>x.Module!="clock"),"retry and exclude local state");
    fake.BeforeAck=null;
    await reopened.PushAsync(fake,default);
    Check(fake.Batch.Single().Revision==2,"new edit survives stale acknowledgement");
    await reopened.PushAsync(fake,default);
    Check(fake.Requests==3,"no uploads after ack");
    var usage=new History(reopened,"activity");
    usage.Record(new("1","Code",start,start.AddMinutes(3)));
    usage.Record(new("2","Mystery",start,start.AddMinutes(1)));
    var catalog=new Catalog(reopened);
    var code=catalog.Get("CODE");
    Check(catalog.Apps.Count()==2 && catalog.Parent(catalog.Resolve(code)).Name=="工作","discover and classify historical apps");
    var totals=catalog.Summary(day);
    Check(totals.Sum(t=>t.Classified)==180 && totals.Sum(t=>t.Seconds)==240,"time coverage and unknown");
    catalog.SaveGroup(new("custom","项目","#A1b2c3"));
    catalog.SaveGroup(new("client","客户","558877","custom"));
    try{catalog.SaveGroup(new("deep","第三级","FFFFFF","client"));throw new Exception("depth");}
    catch(ArgumentException){Check(true,"two levels only");}
    catalog.Edit(["Code","Mystery"],p=>Catalog.Assign(p with {Tags=Catalog.Tags([" 项目 ","#AI","ai"])},"client"));
    catalog.Options(false,true);
    catalog=new Catalog(reopened);
    Check(catalog.Apps.All(p=>p.Tags.Length==2 && catalog.Label(catalog.Resolve(p))=="项目 / 客户") &&
        catalog.Summary(day).Sum(t=>t.Classified)==240,"bulk labels, manual override and restore");
    catalog.Edit(["Code"],p=>Catalog.Assign(p,"web",start.AddMinutes(4)));
    Check(catalog.Resolve(catalog.Get("Code"),start).Id=="client" && catalog.Resolve(catalog.Get("Code")).Id=="web","future only");
    catalog.Edit(["Mystery"],p=>p with {Policy=Recording.Blocked});
    var sampler=new ActivitySampler(usage,catalog);
    sampler.Observe("Code",start.AddSeconds(200));
    sampler.Observe("Mystery",start.AddSeconds(205));
    sampler.Observe("Mystery",start.AddSeconds(210));
    sampler.Observe("Code",start.AddSeconds(215));
    sampler.Observe("Code",start.AddSeconds(220));
    Check(usage.On(day).Count==3 && usage.On(day).Where(catalog.Included).Sum(i=>i.Seconds)==185,"blocked interval and no time leak");
    catalog.Edit(["Code"],p=>p with {Policy=Recording.Excluded});
    sampler.Observe("Code",start.AddSeconds(225));
    Check(!usage.On(day).Any(catalog.Included) && usage.On(day).Sum(i=>i.Seconds)==250,"exclude while preserving data");
    catalog.DeleteGroup("client");
    Check(catalog.Resolve(catalog.Get("Mystery")).Id==Catalog.Unknown,"deleted category fallback");
    await reopened.PushAsync(fake,default);
    Check(fake.Batch.All(x=>x.Module=="activity"),"local profiles never uploaded");
}
finally{File.Delete(path);}
class Fake:ISyncProvider
{
    public bool Fail=true;
    public int Requests;
    public Action? BeforeAck;
    public IReadOnlyList<Change> Batch=[];
    public Task PushAsync(IReadOnlyList<Change> changes,CancellationToken cancellation)
    {
        Requests++;
        if(Fail)throw new IOException();
        Batch=changes;
        BeforeAck?.Invoke();
        return Task.CompletedTask;
    }
    public Task<RemotePage> PullAsync(string? cursor,CancellationToken cancellation)=>throw new NotSupportedException();
}



