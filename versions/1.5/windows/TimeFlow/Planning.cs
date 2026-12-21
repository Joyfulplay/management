using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;

namespace TimeFlow;
public sealed partial class MainWindow
{
    static string Ratio(double a,double b)=>b>0?(a/b).ToString("P0"):"—";
    void Planning()
    {
        var items=db.Read<WorkItem>("task");
        var title=new TextBox{PlaceholderText="任务名称",MaxLength=100};
        var project=new TextBox{PlaceholderText="项目（可选）",MaxLength=60};
        var targets=new TextBox{PlaceholderText="目标进程名，如 Code,msedge",MaxLength=200};
        var count=Number(3,99);var length=Number(25);
        var goals=db.Read<Goal>("goal").OrderByDescending(x=>x.Day).ToList();
        var goal=Number(goals.FirstOrDefault(x=>x.Day<=Today)?.Minutes??100,1440);
        var today=Summary.Read(db,Today,Today);
        var panel=Stack(12,Text("任务计划",19,"193936",true),
            Row(10,Text($"今日已投入 {Duration(today.Seconds)}   ·   每日目标（分钟）"),goal,Btn("从今天生效",()=>{
                db.Save("goal",Today.ToString("O"),Today,new Goal(Today,Value(goal)),false);Go(2);})),
            Pair(title,project,true),targets,Row(10,Text("预计轮数"),count,Text("每轮分钟"),length,Btn("添加任务",()=>{
                if(string.IsNullOrWhiteSpace(title.Text)){Alert("请填写任务名");return;}
                var id=Guid.NewGuid().ToString();
                db.Save("task",id,Today,new WorkItem(id,title.Text.Trim(),project.Text.Trim(),Value(length),Value(count),targets.Text),false);Go(2);},true)));
        var history=db.Read<Round>("round").ToLookup(r=>r.Timer.TaskId);
        foreach(var task in items.OrderBy(x=>x.Done).ThenByDescending(x=>x.Today==Today))
        {
            var group=history[task.Id];
            var actions=Row(8,Btn(task.Done?"重开":"标记完成",()=>{db.Save("task",task.Id,Today,task with{Done=!task.Done},false);Go(2);}));
            if(!task.Done)actions.Children.Add(Btn(task.Today==Today?"移出今天":"加入今天",()=>{
                db.Save("task",task.Id,Today,task with{Today=task.Today==Today?null:Today},false);
                Go(2);
            }));
            if(focus.Current==null&&!task.Done)actions.Children.Add(Btn("开始",()=>Start(task.Title,task.Minutes,task.Id),true));
            panel.Children.Add(Pair(Stack(4,Text((task.Done?"✓ ":"")+task.Project+"  "+task.Title,16,"14796C",true),
                Text($"完成 {group.Count(x=>x.Completed)}/{task.Count} 轮    实际 {Duration(group.Sum(x=>x.Seconds))} / 预计 {task.Count*task.Minutes} 分钟")),actions));
        }
        ContentArea.Children.Add(Card(panel));
    }
    void Insights(DateOnly first,Summary r)
    {
        var tasks=db.Read<WorkItem>("task").ToDictionary(x=>x.Id);
        var work=db.Range<Round>("round",first,day.AddDays(1)).Where(x=>!x.Timer.Rest).ToList();
        var targets=work.ToDictionary(x=>x.Timer.Id,x=>(tasks.GetValueOrDefault(x.Timer.TaskId??"")?.Targets??"")
            .Split([',','，'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));
        var pieces=db.Range<Interval>("focus",first,day);
        var stats=new Analysis(pieces,db.Range<Interval>("activity",first,day).Where(catalog.Included),targets);
        var heat=Stack(8,Text("投入热力图 · 周一至周日",18,"193936",true),Text("每格一小时，颜色越深投入越多。悬停查看时长。"));
        var labels=Row(2,Text("　 "));
        for(int h=0;h<24;h++){var label=Text(h%3==0?h.ToString("00"):"",11);label.Width=20;labels.Children.Add(label);}
        heat.Children.Add(labels);
        double max=Math.Max(1,stats.Hours.Cast<double>().Max());
        for(int w=0;w<7;w++)
        {
            var row=Row(2,Text("一二三四五六日"[w]+" "));
            for(int h=0;h<24;h++)
            {
                var cell=new Border{Width=20,Height=18,CornerRadius=new(3),Background=Brush("14796C"),Opacity=.08+.92*stats.Hours[w,h]/max};
                ToolTipService.SetToolTip(cell,$"{h}:00  {Duration(stats.Hours[w,h])}");
                row.Children.Add(cell);
            }
            heat.Children.Add(row);
        }
        ContentArea.Children.Add(Card(heat));
        var visible=stats.Apps.Values.Sum();
        var panel=Stack(10,Text("专注期间的软件使用",18,"193936",true),
            Text($"覆盖率 {Ratio(visible,stats.Total)}    目标软件占比 {Ratio(stats.Target,stats.Configured)}    切换 {stats.Switches} 次"),
            Text($"未覆盖 {Duration(Math.Max(0,stats.Total-visible))} · 不代表分心。目标占比只计算配置目标的可见时段。",13,"536967"));
        foreach(var app in stats.Apps.OrderByDescending(x=>x.Value).Take(12))
            panel.Children.Add(Pair(Text(catalog.Get(app.Key).Name),Text(Duration(app.Value))));
        ContentArea.Children.Add(Card(panel));
        var detail=Stack(10,Text("任务与节奏 · 按结束日",18,"193936",true));
        foreach(var group in r.Work.GroupBy(x=>tasks.GetValueOrDefault(x.Timer.TaskId??"")?.Project is {Length:>0} p?p:"未分项目"))
            detail.Children.Add(Pair(Text(group.Key),Text(Duration(group.Sum(x=>x.Seconds)))));
        foreach(var group in r.Work.GroupBy(x=>x.Timer.Minutes))
            detail.Children.Add(Pair(Text($"{group.Key} 分钟 · {group.Count()} 轮"),Text("完成率 "+Ratio(group.Count(x=>x.Completed),group.Count()))));
        foreach(var group in r.Work.SelectMany(x=>x.Timer.Events??[]).GroupBy(x=>x.Reason))
            detail.Children.Add(Pair(Text("打断 · "+group.Key),Text(group.Count()+" 次")));
        var goals=db.Read<Goal>("goal").OrderByDescending(x=>x.Day).ToList();
        var totals=pieces.GroupBy(x=>DateOnly.FromDateTime(x.Start.LocalDateTime)).ToDictionary(x=>x.Key,x=>x.Sum(a=>a.Seconds));
        int hit=0;
        for(var d=first;d<=day;d=d.AddDays(1))if(totals.GetValueOrDefault(d)>=(goals.FirstOrDefault(g=>g.Day<=d)?.Minutes??100)*60)hit++;
        detail.Children.Add(Text($"目标达成 {hit}/{span} 天    日均 {Duration(r.Seconds/span)}    活跃 {totals.Count} 天"));
        ContentArea.Children.Add(Card(detail));
    }
}
