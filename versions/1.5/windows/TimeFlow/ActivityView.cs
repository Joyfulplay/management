using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;

namespace TimeFlow;
public sealed partial class MainWindow
{
    readonly StackPanel chart=new(){Spacing=14};
    void ToggleTracking()
    {
        db.Save("tracking","local",Today,!tracking,false);
        tracking=!tracking;
        tracker.Stop();
        sampleDue=DateTimeOffset.MinValue;
        Go(page);
    }
    void Overview()
    {
        Caption.Text=day.ToString("M 月 d 日  dddd",new System.Globalization.CultureInfo("zh-CN"))+"    /    电脑使用";
        if(!demo)HeroActions.Children.Add(Btn(tracking?"暂停记录":"开启自动记录",ToggleTracking,true));
        HeroActions.Children.Add(Btn("查看时间轴  →",()=>Go(1),demo));
        ContentArea.Children.Add(chart);
        RefreshUsage();
        var entries=diary.On(day);
        var excerpt=Text(entries.FirstOrDefault()?.Body??"今天有什么想记下来的？",15,"506565");
        excerpt.MaxLines=2;excerpt.TextTrimming=TextTrimming.CharacterEllipsis;
        var notes=Stack(14,Pair(Text("日记",18,"213F40",true),Text(entries.Count+" 篇",13,"708586")),
            excerpt,Btn(entries.Count==0?"＋  写日记":"打开日记  →",()=>Go(3)));
        var sessions=focus.Log.On(day);
        var title=Pair(Text("番茄专注",18,"213F40",true),Text(Summary.Read(db,day,day).Done+" 轮完成",13,"708586"));
        clock=Text(focus.Current is {} s?Remaining(s):Duration(sessions.Sum(x=>x.Seconds)),25,"CB6C43",true);
        ContentArea.Children.Add(Pair(Card(Stack(12,title,clock,Row(8,
            Btn(focus.Current==null?"开始 25 分钟":"进行中  →",()=>{if(focus.Current==null)Start("专注",25);else Go(2);},true),
            Btn("自定义",()=>Go(2))))),Card(notes),true));
        var selected=db.Read<WorkItem>("task").Where(t=>t.Today==day&&!t.Done).ToList();
        if(selected.Count>0){
            var plan=Stack(9,Pair(Text($"我的一天 · 待办 {selected.Count}",18,"14796C",true),Btn("管理任务",()=>Go(2,Today))));
            foreach(var task in selected.Take(5)){
                var action=Btn(focus.Current==null?"开始":"查看计时",()=>{
                    if(focus.Current==null)Start(task.Title,task.Minutes,task.Id);else Go(2,Today);
                });
                plan.Children.Add(Pair(Text($"{task.Title}   ·   {task.Minutes} 分钟"),action));
            }
            ContentArea.Children.Add(Card(plan));
        }
        PhoneStats();
    }
    void Timeline()
    {
        ContentArea.Children.Add(chart);
        RefreshUsage();
    }
    void RefreshUsage()
    {
        var data=usage.On(day).Where(catalog.Included).ToList();
        Total.Text=Duration(data.Sum(x=>x.Seconds));
        var byApp=catalog.State.ByApp;
        void Switch(bool value)
        {
            if(value!=byApp && SaveCatalog(()=>catalog.Options(catalog.State.Automatic,value)))RefreshUsage();
        }
        var apps=data.GroupBy(x=>{
            var app=catalog.Get(x.Title);
            return byApp?app.Process:catalog.Parent(catalog.Resolve(app,x.Start)).Id;
        }).OrderByDescending(x=>x.Sum(y=>y.Seconds)).ToList();
        var summary=Stack(13,Pair(Row(12,Text("使用分布",18,"213F40",true),
            Btn("分类",()=>Switch(false),!byApp),Btn("应用",()=>Switch(true),byApp),Btn("管理归类",()=>{managing=false;Go(5);})),
            Text(demo?"示例数据":tracking?"●  正在记录":"记录已关闭",13,"34786E")));
        if(data.Count==0)
        {
            summary.Children.Add(new Border{Height=13,Background=Brush("EDF2F1"),CornerRadius=new(6)});
            summary.Children.Add(Text(day!=Today?"这一天没有应用记录。":tracking?"等待首次采样，约 5 秒后显示。":"开启后每 5 秒记录一次前台应用名。空闲超过 3 分钟暂停，退出程序后停止。",14,"667C7D"));
        }
        else
        {
            var bar=new Grid{Height=18,CornerRadius=new(7)};
            var list=new VariableSizedWrapGrid{Orientation=Orientation.Horizontal,ItemWidth=185,ItemHeight=28,
                MaximumRowsOrColumns=3,Height=apps.Count>3?56:28};
            for(int i=0;i<Math.Min(6,apps.Count);i++)
            {
                bool rest=i==5&&apps.Count>6;
                string name=rest?"其他":byApp?catalog.Get(apps[i].Key).Name:catalog.Find(apps[i].Key).Name;
                var color=rest?"B8C6C5":byApp?Colors[i]:catalog.Find(apps[i].Key).Color;
                var seconds=(rest?apps.Skip(5).SelectMany(g=>g):apps[i].AsEnumerable()).Sum(x=>x.Seconds);
                bar.ColumnDefinitions.Add(new(){Width=new(seconds,GridUnitType.Star)});
                var block=new Border{Background=Brush(color)};
                Grid.SetColumn(block,i);bar.Children.Add(block);
                var label=Text(name,13);label.MaxWidth=90;label.MaxLines=1;label.TextTrimming=TextTrimming.CharacterEllipsis;
                list.Children.Add(Row(7,new Border{Background=Brush(color),Width=9,Height=9,CornerRadius=new(5)},label,
                    Text(Duration(seconds),12,"648181")));
            }
            summary.Children.Add(bar);
            summary.Children.Add(list);
        }
        chart.Children.Clear();
        chart.Children.Add(Card(summary));
        if(page!=1)return;
        var rows=Stack(13,Pair(Text("活动明细",18,"213F40",true),Text("按开始时间倒序",13,"758586")));
        var items=focus.Breaks.On(day).Select(x=>(Item:x,Kind:"休息")).Concat(data.Select(x=>(Item:x,Kind:"应用"))).Concat(focus.Log.On(day).Select(x=>(Item:x,Kind:"专注")))
            .OrderByDescending(x=>x.Item.Start).ToList();
        if(items.Count==0)rows.Children.Add(Text("这一天还没有活动。"));
        foreach(var (item,kind) in items.Take(100))
        {
            var app=kind=="应用"?catalog.Get(item.Title):null;
            var group=app==null?null:catalog.Resolve(app,item.Start);
            var line=Columns("a a 1* 1*",Dot(group?.Color??"E49059"),
                Text($"{item.Start.LocalDateTime:HH:mm:ss} – {item.End.LocalDateTime:HH:mm:ss}",13,"577071"),
                Short(app?.Name??item.Title),Short(group==null?kind:catalog.Label(group),13,"476C68"));
            rows.Children.Add(Pair(line,Text(Duration(item.Seconds),13,"557573")));
        }
        if(items.Count>100)rows.Children.Add(Text("显示最近 100 条记录",12,"637777"));
        chart.Children.Add(Card(rows));
    }
    void Settings()
    {
        DesktopSettings();
        var toggle=Btn(tracking?"暂停记录":"开启记录",ToggleTracking);
        toggle.IsEnabled=!demo;
        ContentArea.Children.Add(Card(Stack(14,Pair(Text("前台应用记录",18,"183D39",true),toggle),
            Text("每 5 秒采样前台进程名和时段，本机保存程序路径以显示图标，不采集窗口标题或网址。连续 3 分钟无输入后暂停。最小化或驻留托盘时仍会记录，退出程序后停止。",14,"577071"))));
        ContentArea.Children.Add(Card(Stack(12,Text("存储与同步",18,"183D39",true),
            Text(demo?"示例保存在内存中，退出示例后丢弃。":"本机 SQLite 数据库（未加密）\n"+System.IO.Path.Combine(folder,"timeflow.db")),
            Text("局域网同步可在上方开启，不依赖云端。",14,"577071"))));
    }
}
