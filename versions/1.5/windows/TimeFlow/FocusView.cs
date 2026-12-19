using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;
namespace TimeFlow;
public sealed partial class MainWindow
{
    static string Remaining(Session s)
    {
        int t=Math.Max(0,(int)Math.Ceiling((s.Due-(s.Held??DateTimeOffset.Now)).TotalSeconds));
        return $"{t/60:00}:{t%60:00}";
    }
    void Start(string title,int minutes,string? task=null)
    {
        focus.Start(string.IsNullOrWhiteSpace(title)?"专注":title.Trim(),minutes,DateTimeOffset.Now,task);
        Go(2,Today);
    }
    static NumberBox Number(int value,int max=180)=>new(){Value=value,Minimum=1,Maximum=max,Width=114,SpinButtonPlacementMode=NumberBoxSpinButtonPlacementMode.Inline};
    static int Value(NumberBox n)=>double.IsFinite(n.Value)?(int)Math.Clamp(n.Value,1,n.Maximum):1;
    void FocusPage()
    {
        var p=focus.Plan;
        if(focus.Current is {} s)
        {
            clock=Text(Remaining(s),58,"16796E",true);
            var box=Stack(13,Text(s.Title+(s.Held!=null?" · 已暂停":""),21,"193936",true),clock,
                Text($"计划 {s.Minutes} 分钟   ·   延长 {s.Extra} 分钟   ·   打断 {s.Events?.Length??0} 次"),
                Row(8,Btn(s.Held==null?"暂停":"继续",()=>{focus.Toggle(DateTimeOffset.Now);Go(2);},true),
                Btn("加 5 分钟",()=>{focus.Extend();Go(2);}),
                Btn("提前结束",()=>{focus.Finish(DateTimeOffset.Now);Go(2);})));
            if(!s.Rest&&s.Held==null)
            {
                var reason=new ComboBox{ItemsSource=new[]{"消息","来电","临时事务","主动离开","其他"},SelectedIndex=0};
                box.Children.Add(Row(9,reason,Btn("记录打断",()=>{focus.Interrupt(DateTimeOffset.Now,(string)reason.SelectedItem);Go(2);})));
            }
            ContentArea.Children.Add(Card(box));
        }
        else
        {
            if(focus.Cycle.Offer)ContentArea.Children.Add(Card(Row(12,Text(focus.Long?"本组完成":"本轮完成",18),
                Btn($"开始{(focus.Long?"长":"短")}休息 · {focus.RestMinutes} 分钟",()=>{focus.Rest(DateTimeOffset.Now);Go(2);},true),
                Btn("跳过休息",()=>{focus.Rest(DateTimeOffset.Now,true);Go(2);}))));
            var title=new TextBox{PlaceholderText="本轮要做什么？（选填）",MaxLength=120};
            var minutes=Number(25);
            ContentArea.Children.Add(Card(Stack(13,Text($"开始专注   ·   本组已完成 {focus.Cycle.Count} / {p.Cycle} 轮",20,"193936",true),title,
                Row(8,minutes,Text("分钟"),Btn("15",()=>minutes.Value=15),Btn("25",()=>minutes.Value=25),Btn("50",()=>minutes.Value=50),
                Btn("开始专注",()=>Start(title.Text,Value(minutes)),true)))));
        }
        var a=Number(p.Short);var b=Number(p.Long);var c=Number(p.Cycle,20);
        var notify=new CheckBox{Content="托盘通知",IsChecked=p.Notify};
        var sound=new CheckBox{Content="提示音",IsChecked=p.Sound};
        var auto=new CheckBox{Content="自动开始休息",IsChecked=p.Auto};
        ContentArea.Children.Add(Card(Stack(12,Row(10,Text("短休"),a,Text("长休"),b,Text("每几轮长休"),c),
            Row(10,auto,notify,sound,Btn("保存节奏",()=>{focus.Configure(new(Value(a),Value(b),Value(c),notify.IsChecked==true,sound.IsChecked==true,auto.IsChecked==true));Go(2);Alert("已保存");})))));
        Planning();
        Report();
    }
    int span=7;
    void Report()
    {
        var first=day.AddDays(1-span);
        var r=Summary.Read(db,first,day);
        var bar=Row(8,Text("专注分析",19,"193936",true));
        foreach(var count in new[]{1,7,30})bar.Children.Add(Btn(count==1?"当天":$"近 {count} 天",()=>{span=count;Go(2);},count==span));
        var panel=Stack(12,bar,Text($"{first:M/d} — {day:M/d}     净专注 {Duration(r.Seconds)}     完成 {r.Done}/{r.Work.Length} 轮     完成率 {r.Rate}",17,"14796C",true),
            Text($"打断 {r.Work.Sum(x=>x.Timer.Events?.Length??0)} 次    暂停 {Duration(r.Work.Sum(x=>x.Timer.Pauses?.Sum(y=>(y.End-y.Start).TotalSeconds)??0))}    休息 {Duration(r.Rest.Sum(x=>x.Seconds))}    跳过 {r.Rest.Count(x=>x.Skipped)} 次"));
        var days=db.Range<Interval>("focus",first,day).GroupBy(x=>x.Start.LocalDateTime.Date)
            .ToDictionary(x=>x.Key,x=>x.Sum(y=>y.Seconds));
        var max=Math.Max(1,days.Values.DefaultIfEmpty().Max());
        var trend=Stack(8);
        for(var d=day;d>=first;d=d.AddDays(-1))
        {
            var date=d;
            var value=days.GetValueOrDefault(d.ToDateTime(TimeOnly.MinValue));
            trend.Children.Add(Pair(Row(12,Btn(d.ToString("MM/dd"),()=>{span=1;Go(2,date);}),
                new ProgressBar{Width=300,Maximum=max,Value=value,Foreground=Brush("168477")}),Text(Duration(value))));
        }
        panel.Children.Add(new ScrollViewer{Content=trend,MaxHeight=300});
        ContentArea.Children.Add(Card(panel));
        ReviewPage(first,r);
        Insights(first,r);
        var list=Stack(10,Text("当日记录 · "+day.ToString("M/d"),18,"193936",true));
        foreach(var item in db.Read<Round>("round",day).OrderByDescending(x=>x.End))
            list.Children.Add(Pair(Text($"{item.Timer.Start.LocalDateTime:HH:mm} — {item.End.LocalDateTime:HH:mm}    {item.Timer.Title}"),Text($"{(item.Skipped?"跳过":item.Completed?"完成":"提前结束")}  ·  {Duration(item.Seconds)}")));
        if(list.Children.Count==1)list.Children.Add(Text("当日暂无已结算的新轮次。"));
        ContentArea.Children.Add(Card(list));
    }
}



