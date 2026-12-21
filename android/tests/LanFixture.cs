using TimeFlow.Core;
using System.Diagnostics;
using System.Security.Cryptography;
static class LanFixture
{
    public static async Task Run(string java,string cp)
    {
        using var db=new Store(":memory:");
        var today=DateOnly.FromDateTime(DateTime.Today);
        new Diary(db).Save(new(Guid.NewGuid().ToString(),today,"来自电脑",DateTimeOffset.Now));
        new Focus(db).Configure(new Rhythm(Cycle:6));
        db.Save("goal",today.ToString("O"),today,new Goal(today,75),false);
        var plannedId=Guid.NewGuid().ToString();
        db.Save("task",plannedId,today,new WorkItem(plannedId,"电脑计划","阅读",25,1,"",false,today),false);
        var key=RandomNumberGenerator.GetBytes(16);
        using var server=new LanServer(key, index=>Task.FromResult(db.Snapshot(index)),d=>Task.FromResult(db.Accept(d)),true);
        var info=new ProcessStartInfo(java){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true};
        info.ArgumentList.Add("-cp");info.ArgumentList.Add(cp);info.ArgumentList.Add("local.timeflow.LanTestKt");
        using var process=Process.Start(info)!;
        await process.StandardInput.WriteLineAsync(Convert.ToHexString(key));
        process.StandardInput.Close();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(40));
        if(process.ExitCode!=0||!db.Read<WorkItem>("task").Single(t=>t.Id!=plannedId).Done||db.Read<Note>("diary").Single().Body!="手机修改"
            ||db.Read<Note>("noteHistory").Count!=1||db.Read<Round>("round").Single().Seconds!=1500
            ||db.Read<WorkItem>("task").Single(t=>t.Id!=plannedId).Today!=today
            ||db.Read<UsageDay>("phoneDay").Single().Screen!=new ScreenSummary(3900,3,2,false))throw new Exception("LAN fixture failed");
        Console.WriteLine("PASS Windows SQLite roundtrip and backup");
    }
}
