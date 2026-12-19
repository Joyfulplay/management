using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;

namespace TimeFlow;
public sealed partial class MainWindow
{
    static string Remaining(Session s)
    {
        int t=Math.Max(0,(int)Math.Ceiling((s.Due-DateTimeOffset.Now).TotalSeconds));
        return $"{t/60:00}:{t%60:00}";
    }
    void Start(string title,int minutes)
    {
        focus.Start(string.IsNullOrWhiteSpace(title)?"专注":title.Trim(),minutes,DateTimeOffset.Now);
        Go(2,Today);
    }
    void FocusPage()
    {
        if(focus.Current is {} s)
        {
            clock=Text(Remaining(s),64,"16796E",true);
            ContentArea.Children.Add(Card(Stack(20,Text(s.Title,22,"193936",true),clock,
                Row(12,Btn("延长 5 分钟",()=>{focus.Extend();Go(2);}),
                    Btn("结束并记录",()=>{focus.Finish(DateTimeOffset.Now);Go(2);},true)))));
        }
        else
        {
            var title=new TextBox{PlaceholderText="本轮要做什么？（选填）",MaxLength=120};
            var minutes=new NumberBox{Value=25,Minimum=1,Maximum=180,SpinButtonPlacementMode=NumberBoxSpinButtonPlacementMode.Inline};
            ContentArea.Children.Add(Card(Stack(18,Text("开始一段专注",21,"193936",true),title,Row(10,minutes,Text("分钟")),
                Row(9,Btn("15 分钟",()=>minutes.Value=15),Btn("25 分钟",()=>minutes.Value=25),Btn("50 分钟",()=>minutes.Value=50)),
                Btn("开始专注",()=>Start(title.Text,double.IsNaN(minutes.Value)?25:(int)Math.Clamp(minutes.Value,1,180)),true))));
        }
        var history=Stack(12,Text("今日专注",18,"193936",true));
        var records=focus.Log.On(Today);
        foreach(var r in records)history.Children.Add(Pair(Text($"{r.Start:HH:mm}    {r.Title}"),Text(Duration(r.Seconds))));
        if(records.Count==0)history.Children.Add(Text("完成或提前结束后，本轮时间会出现在这里。",14,"617978"));
        ContentArea.Children.Add(Card(history));
    }
}
