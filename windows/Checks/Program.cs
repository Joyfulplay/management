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
