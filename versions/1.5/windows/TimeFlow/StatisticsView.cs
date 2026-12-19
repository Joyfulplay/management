using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;

namespace TimeFlow;

public sealed partial class MainWindow
{
    int reportYear;
    string? reportProcess;

    void Statistics()
    {
        ContentArea.Children.Add(Btn("查看专注分析  →",()=>Go(2,Today)));
        var through=reportYear==Today.Year?Today:new DateOnly(reportYear,12,31);
        var reports=catalog.Annual(through);
        var previous=Btn("上一年",()=>{reportYear--;Go(6);});
        previous.IsEnabled=reportYear>1;
        var next=Btn("下一年",()=>{reportYear++;Go(6);});
        next.IsEnabled=reportYear<Today.Year;
        var years=Row(10,previous,Text($"{reportYear} 年",17,"193536",true),next);
        ContentArea.Children.Add(Pair(years,Row(8,Btn("今年",()=>{reportYear=Today.Year;Go(6);}),Btn("刷新",()=>Go(6)))));
        var apps=reports.Select(r=>r.App).Concat(catalog.Apps.Where(a=>a.Policy==Recording.Normal)
            .OrderBy(a=>a.Name)).DistinctBy(a=>a.Process).ToList();
        if(apps.Count==0)
        {
            ContentArea.Children.Add(Card(Stack(9,Text("暂无可统计的软件",18,"193536",true),
                Text("在概览中开启记录后，使用过的软件会出现在这里。已排除或禁止记录的软件不参与统计。",14,"587472"),
                Btn("前往概览",()=>Go(0,Today)))));
            return;
        }
        var appIndex=Math.Max(0,apps.FindIndex(a=>a.Process==reportProcess));
        var picker=Choice(apps.Select(a=>a.Name==a.Process?a.Name:$"{a.Name}  ·  {a.Process}"),appIndex);
        picker.IsTextSearchEnabled=true;
        ContentArea.Children.Add(Columns("a 1* a",Text("选择软件",14,"193536",true),picker,
            Text($"截至 {through:MM 月 dd 日}  ·  {reports.Count} 款有记录",13,"587472")));
        var detail=Stack(16);
        ContentArea.Children.Add(detail);
        var byProcess=reports.ToDictionary(r=>r.App.Process);
        void Render(int index)
        {
            if(index<0)return;
            reportProcess=apps[index].Process;
            detail.Children.Clear();
            if(!byProcess.TryGetValue(reportProcess,out var r))
            {
                detail.Children.Add(Card(Text($"{reportYear} 年没有这款软件的使用记录。可切换年份或选择其他软件。")));
                return;
            }
            StackPanel Metric(string label,string value)=>Stack(5,Text(label,13,"587472"),Text(value,20,"136D64",true));
            detail.Children.Add(Card(Stack(14,
                Pair(Short(r.App.Name,18,"193536",true),Text($"最近使用  {r.Last.LocalDateTime:MM/dd HH:mm}",13,"587472")),
                Columns("1* 2* 1* 2*",Metric("使用次数",$"{r.Count:N0} 次"),Metric("累计时长",Duration(r.Seconds)),
                    Metric("使用天数",$"{r.Days} 天"),Metric("平均每次",Duration(r.Seconds/r.Count))),
                Text("连续在前台使用算 1 次，切走再回来另算。仅统计已记录的时间，无法推算启动次数或操作内容。",12,"587472"))));
            string[] slots=["00–04 时","04–08 时","08–12 时","12–16 时","16–20 时","20–24 时"];
            string[] weekdays=["周一","周二","周三","周四","周五","周六","周日"];
            detail.Children.Add(Pair(Distribution("常用时段",slots,r.Periods),Distribution("每周分布",weekdays,r.Weekdays),true));
            var months=Stack(10,Text("每月使用时长",16,"193536",true));
            var bars=new Grid{ColumnSpacing=6};
            var peak=r.Months.Max();
            for(int i=0;i<12;i++)
            {
                bars.ColumnDefinitions.Add(new());
                double seconds=r.Months[i];
                var column=new Border{Height=seconds>0?Math.Max(2,90*seconds/peak):0,CornerRadius=new(4,4,0,0),
                    VerticalAlignment=VerticalAlignment.Bottom,Background=Brush(seconds==peak?"14786E":"8ACABD")};
                var label=Text($"{i+1}月",12,i>=through.Month?"9DADAC":"526C69");
                label.HorizontalAlignment=HorizontalAlignment.Center;
                var item=Stack(6,new Border{Height=90,Background=Brush("F3F8F7"),Child=column},label);
                ToolTipService.SetToolTip(item,i>=through.Month?"尚未到来":Duration(seconds));
                Grid.SetColumn(item,i);
                bars.Children.Add(item);
            }
            months.Children.Add(bars);
            months.Children.Add(Text($"最高月份  {Array.IndexOf(r.Months,peak)+1} 月  ·  {Duration(peak)}     将鼠标停在柱上查看各月时长",12,"587472"));
            detail.Children.Add(Card(months));
        }
        picker.SelectionChanged+=(_,_)=>Render(picker.SelectedIndex);
        Render(appIndex);
    }

    static Border Distribution(string title,string[] labels,double[] values)
    {
        var panel=Stack(10,Text(title,16,"193536",true));
        var peak=values.Max();
        for(int i=0;i<labels.Length;i++)
        {
            var value=values[i];
            var bar=new ProgressBar{Maximum=peak,Value=value,Foreground=Brush(value==peak?"14786E":"8ACABD"),
                VerticalAlignment=VerticalAlignment.Center};
            panel.Children.Add(Columns("58 1* 100",Text(labels[i],13,"526C69"),bar,
                Text(value>0?Duration(value):"—",13,"193536",value==peak)));
        }
        return Card(panel);
    }
}

