using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;
namespace TimeFlow;
public sealed partial class MainWindow
{
    LanServer? server;
    string? secret;
    string syncMessage="未配对";
    TextBlock? syncLabel;
    int epoch;
    DateTimeOffset nextDesktopRefresh;
    DateOnly lastDesktopDay;
    CatalogState? lastCatalog;
    void StopLan(){
        epoch++;
        server?.Dispose();server=null;
        syncLabel=null;secret=null;syncMessage="未配对";
    }
    void StartLan()
    {
        if(demo)return;
        secret=db.Read<string>("lanKey").FirstOrDefault();
        if(string.IsNullOrEmpty(secret))return;
        var queue=DispatcherQueue;
        int generation=++epoch;
        Task<T> Ui<T>(Func<T> operation)
        {
            var done=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            if(!queue.TryEnqueue(()=>{
                if(generation!=epoch||demo){done.TrySetCanceled();return;}
                try{done.SetResult(operation());}
                catch(Exception e){done.TrySetException(e);}
            }))done.TrySetCanceled();
            return done.Task;
        }
        try{
            server=new LanServer(Convert.FromHexString(secret), index=>Ui(()=>{
                if(!Flush())throw new IOException();
                var refresh=lastDesktopDay!=Today||lastCatalog!=catalog.State||DateTimeOffset.UtcNow>=nextDesktopRefresh;
                if(refresh)for(int i=0;i<7;i++){
                    var date=Today.AddDays(-i);
                    var totals=usage.On(date).Where(catalog.Included).GroupBy(a=>catalog.Get(a.Title).Name).OrderBy(g=>g.Key)
                        .ToDictionary(g=>g.Key,g=>(long)g.Sum(x=>x.Seconds*1000));
                    db.Save("desktopDay",date.ToString("O"),date,new UsageDay(date.ToString("O"),totals),false);
                }
                if(refresh){
                    lastCatalog=catalog.State;lastDesktopDay=Today;
                    nextDesktopRefresh=DateTimeOffset.UtcNow.AddMinutes(1);
                }
                return db.Snapshot(index);
            }), delta=>Ui(()=>{
                if(!Flush())throw new IOException();
                int count=db.Accept(delta);
                if(count>0){
                    focus=new(db);
                    if(page==3&&activeNote!=null&&delta.Rows.ContainsKey("diary/"+activeNote.Id)){
                        activeNote=diary.On(day).FirstOrDefault(x=>x.Id==activeNote.Id);
                        Go(3);
                    }else if(page==0||page==1)Go(page);
                    else Alert("已收到同步更新，重新打开本页查看。");
                }
                syncMessage=$"最近同步 {DateTime.Now:HH:mm:ss} · 收到 {count} 条更新";
                if(syncLabel!=null)syncLabel.Text=syncMessage;
                Status.Text="已同步 "+DateTime.Now.ToString("HH:mm");
                return count;
            }));
            syncMessage="已开启 · 等待安卓连接";
            Status.Text="局域网同步开启";
        }catch(Exception e) when(e is SocketException or FormatException){
            syncMessage="无法启动同步，请检查端口或重新配对。";
        }
    }
    void LanPanel()
    {
        if(demo)return;
        syncLabel=Text(syncMessage,15,"14796C",true);
        var panel=Stack(10,Text("局域网自动同步",19,"193936",true),syncLabel,
            Text("与受信任的安卓设备同步日记、任务、已结算轮次、评分、目标、节奏及最近 7 天可见应用的每日用时。仅在私人网络启用。"));
        if(string.IsNullOrEmpty(secret)){
            panel.Children.Add(Btn("开启并生成配对码",()=>{
                db.Save("lanKey","local",Today,Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),false);
                StartLan();Go(4);
            },true));
        }else{
            var addresses=System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(x=>x.OperationalStatus==System.Net.NetworkInformation.OperationalStatus.Up)
                .SelectMany(x=>x.GetIPProperties().UnicastAddresses).Select(x=>x.Address)
                .Where(x=>LanServer.Local(x)&&!IPAddress.IsLoopback(x));
            panel.Children.Add(Text("本机地址  "+string.Join("  ·  ",addresses)+"    端口 43851"));
            var code=Text("手机设置中输入配对码。持有码即可同步，请勿公开。");
            code.IsTextSelectionEnabled=true;
            panel.Children.Add(code);
            panel.Children.Add(Row(8,Btn("显示 / 隐藏配对码",()=>code.Text=code.Text==secret?"配对码已隐藏":secret),
                Btn("关闭并撤销配对",()=>{
                    StopLan();db.Save("lanKey","local",Today,"",false);Status.Text="仅保存在本机";Go(4);
                })));
        }
        ContentArea.Children.Add(Card(panel));
    }
    void PhoneStats()
    {
        var info=db.Read<UsageDay>("phoneDay",day).FirstOrDefault();
        if(info==null)return;
        var box=Stack(8,Text("安卓用时 · "+Duration(info.Apps.Values.Sum()/1000d),18,"193936",true));
        if(info.Screen is {} s){
            box.Children.Add(Text($"交互亮屏 {Duration(s.InteractiveMs/1000d)}    点亮 {s.Wakes} 次    锁屏隐藏 {s.Dismissals} 次",16,"14796C",true));
            box.Children.Add(Text((s.Partial?"起始事件缺失，仅含已知区间。":"")+"来自安卓系统事件，包含锁屏交互，未与应用时长相加。",13,"536967"));
        }
        foreach(var pair in info.Apps.OrderByDescending(x=>x.Value))
            box.Children.Add(Pair(Text(pair.Key),Text(Duration(pair.Value/1000d))));
        ContentArea.Children.Add(Card(box));
    }
}
