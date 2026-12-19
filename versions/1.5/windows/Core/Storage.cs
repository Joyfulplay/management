using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace TimeFlow.Core;

public record Change(string Source, string Module, string Id, long Revision, string Json, long Modified);
public record RemotePage(string? Cursor, IReadOnlyList<Change> Changes);

// Providers must encrypt before upload and authenticate before returning plaintext.
// A retry of the same (source,module,id,revision) is idempotent.
public interface ISyncProvider
{
    Task PushAsync(IReadOnlyList<Change> changes, CancellationToken cancellation);
    Task<RemotePage> PullAsync(string? cursor, CancellationToken cancellation);
}

public sealed partial class Store : IDisposable
{
    readonly SqliteConnection db;
    public string Source { get; }
    public Store(string path)
    {
        db = new(new SqliteConnectionStringBuilder { DataSource=path, Pooling=false }.ToString());
        db.Open();
        using var init=db.CreateCommand();
        init.CommandText="""
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS device(id TEXT PRIMARY KEY);
            INSERT INTO device SELECT lower(hex(randomblob(16))) WHERE NOT EXISTS (SELECT 1 FROM device);
            CREATE TABLE IF NOT EXISTS records(
              module TEXT, id TEXT, day TEXT, body TEXT, rev INTEGER, modified INTEGER, pending INTEGER,
              PRIMARY KEY(module,id));
            CREATE TABLE IF NOT EXISTS lan_versions(module TEXT,id TEXT,rev INTEGER,stamp INTEGER,PRIMARY KEY(module,id));
            CREATE INDEX IF NOT EXISTS byDay ON records(module,day);
            CREATE INDEX IF NOT EXISTS queue ON records(pending,modified);
            SELECT id FROM device;
            """;
        init.ExecuteNonQuery();
        init.CommandText="SELECT id FROM device";
        Source=(string)init.ExecuteScalar()!;
    }
    SqliteTransaction? active;
    internal void Atomic(Action action)
    {
        using var transaction=db.BeginTransaction(); active=transaction; try {
        action();
        transaction.Commit(); } finally { active=null; }
    }
    public List<T> Range<T>(string module,DateOnly from,DateOnly to)
    {
        using var c=db.CreateCommand(); c.Transaction=active;
        c.CommandText="SELECT body FROM records WHERE module=$m AND day BETWEEN $a AND $b ORDER BY day DESC,modified DESC";
        c.Parameters.AddWithValue("$m",module);
        c.Parameters.AddWithValue("$a",from.ToString("O"));
        c.Parameters.AddWithValue("$b",to.ToString("O"));
        using var reader=c.ExecuteReader();
        List<T> items=[];
        while(reader.Read())items.Add(JsonSerializer.Deserialize<T>(reader.GetString(0))!);
        return items;
    }
    public void Save<T>(string module,string id,DateOnly day,T item,bool share=true)
    {
        using var c=db.CreateCommand(); c.Transaction=active;
        c.CommandText="""
            INSERT INTO records VALUES($m,$i,$d,$b,1,$t,$p)
            ON CONFLICT(module,id) DO UPDATE SET day=$d,body=$b,rev=rev+1,modified=max(modified+1,$t,coalesce((SELECT stamp/2+1 FROM lan_versions WHERE module=$m AND id=$i),0)),pending=$p
            WHERE body<>$b OR day<>$d
            """;
        c.Parameters.AddWithValue("$m",module);
        c.Parameters.AddWithValue("$i",id);
        c.Parameters.AddWithValue("$d",day.ToString("O"));
        c.Parameters.AddWithValue("$b",JsonSerializer.Serialize(item));
        c.Parameters.AddWithValue("$t",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        c.Parameters.AddWithValue("$p",share);
        c.ExecuteNonQuery();
    }
    public List<T> Read<T>(string module, DateOnly? day=null)
    {
        using var c=db.CreateCommand(); c.Transaction=active;
        c.CommandText="SELECT body FROM records WHERE module=$m "+
            (day.HasValue?"AND day=$d ":"")+"ORDER BY modified DESC";
        c.Parameters.AddWithValue("$m",module);
        if(day.HasValue)c.Parameters.AddWithValue("$d",day.Value.ToString("O"));
        using var r=c.ExecuteReader();
        List<T> result=[];
        while(r.Read())result.Add(JsonSerializer.Deserialize<T>(r.GetString(0))!);
        return result;
    }
    internal IEnumerable<string> ActivityProcesses()
    {
        using var c=db.CreateCommand(); c.Transaction=active;
        c.CommandText="SELECT DISTINCT json_extract(body,'$.Title') FROM records WHERE module='activity'";
        using var r=c.ExecuteReader();
        while(r.Read()) yield return r.GetString(0);
    }
    internal IEnumerable<Interval> ActivityRange(DateOnly? from, DateOnly? through=null)
    {
        using var c=db.CreateCommand(); c.Transaction=active;
        c.CommandText="SELECT body FROM records WHERE module='activity' AND day BETWEEN $from AND $through";
        c.Parameters.AddWithValue("$through",(through??DateOnly.MaxValue).ToString("O"));
        c.Parameters.AddWithValue("$from",(from??DateOnly.MinValue).ToString("O"));
        using var r=c.ExecuteReader();
        while(r.Read()) yield return JsonSerializer.Deserialize<Interval>(r.GetString(0))!;
    }
    public async Task PushAsync(ISyncProvider provider,CancellationToken token)
    {
        List<Change> batch=[];
        using(var c=db.CreateCommand())
        {
            c.CommandText="SELECT module,id,rev,body,modified FROM records WHERE pending=1 ORDER BY modified LIMIT 100";
            using var r=c.ExecuteReader();
            while(r.Read())batch.Add(new(Source,r.GetString(0),r.GetString(1),r.GetInt64(2),r.GetString(3),r.GetInt64(4)));
        }
        if(batch.Count==0)return;
        await provider.PushAsync(batch,token);
        foreach(var row in batch)
        {
            using var c=db.CreateCommand(); c.Transaction=active;
            c.CommandText="UPDATE records SET pending=0 WHERE module=$m AND id=$i AND rev=$r";
            c.Parameters.AddWithValue("$m",row.Module);
            c.Parameters.AddWithValue("$i",row.Id);
            c.Parameters.AddWithValue("$r",row.Revision);
            c.ExecuteNonQuery();
        }
    }
    public void Dispose()=>db.Dispose();
}



