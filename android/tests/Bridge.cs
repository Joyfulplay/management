using TimeFlow.Core;
if(args.Length==2){await LanFixture.Run(args[0],args[1]);return;}
using var db=new Store(":memory:");
var peer=new Exchange(db);
if(args.Length==0){
    var f=new Focus(db);
    var start=DateTimeOffset.Parse("2026-01-10T12:00:00+08:00");
    f.Start("Windows测试",25,start);
    f.Toggle(start.AddMinutes(10));
    f.Toggle(start.AddMinutes(12));
    f.Finish(start.AddMinutes(27));
    File.WriteAllText("out/bridge/windows.json",peer.Export(true));
}else{
    var json=File.ReadAllText("out/bridge/android.json");
    if(peer.Import(json)!=3||peer.Import(json)!=0||db.Read<Round>("round").Sum(x=>x.Seconds)!=3000)throw new Exception();
    Console.WriteLine("PASS Android to Windows");
}

