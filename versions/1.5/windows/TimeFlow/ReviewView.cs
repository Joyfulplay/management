using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;
using Windows.Storage.Pickers;
namespace TimeFlow;
public sealed partial class MainWindow
{
    static string Recap(Summary r)=> $"净专注 {Duration(r.Seconds)}，完成 {r.Done}/{r.Work.Length} 轮，完成率 {r.Rate}，打断 {r.Work.Sum(x=>x.Timer.Events?.Length??0)} 次。";
    void ReviewPage(DateOnly first,Summary report)
    {
        var previous=Summary.Read(db,first.AddDays(-span),first.AddDays(-1));
        var reviews=db.Read<Review>("review").ToDictionary(x=>x.Id);
        var rated=report.Work.Where(x=>reviews.ContainsKey(x.Timer.Id)).ToList();
        var delta=report.Seconds-previous.Seconds;
        var panel=Stack(10,Text("区间回顾",18,"193936",true),Text(Recap(report)),
            Text($"较前 {span} 天{(delta>=0?"增加":"减少")} {Duration(Math.Abs(delta))}    评分 "+(rated.Count==0?"—":$"{rated.Average(x=>reviews[x.Timer.Id].Stars):F1} / 5（{rated.Count} 轮）")),
            Row(9,Btn("导出区间 CSV",()=>SaveFile(".csv",Exchange.Csv(report.Work))),
                Btn("在日记中回顾",()=>Go(3))));
        var choices=report.Work.OrderByDescending(r=>r.End).ToList();
        if(choices.Count>0){
            var pick=new ComboBox{Width=310,ItemsSource=choices.Select(x=>$"{x.Timer.Start.LocalDateTime:M/d HH:mm} · {x.Timer.Title}").ToList(),SelectedIndex=0};
            var stars=Number(5,5);
            var note=new TextBox{PlaceholderText="本轮备注（选填）",MaxLength=500};
            void LoadReview(){
                if(pick.SelectedIndex<0)return;
                var v=reviews.GetValueOrDefault(choices[pick.SelectedIndex].Timer.Id);
                stars.Value=v?.Stars??5;note.Text=v?.Text??"";
            }
            pick.SelectionChanged+=(_,_)=>LoadReview();LoadReview();
            panel.Children.Add(Row(8,pick,stars,Btn("保存评分",()=>{
                if(pick.SelectedIndex<0)return;
                var entry=choices[pick.SelectedIndex];
                db.Save("review",entry.Timer.Id,DateOnly.FromDateTime(entry.End.LocalDateTime),new Review(entry.Timer.Id,Value(stars),note.Text),false);Go(2);
            })));
            panel.Children.Add(note);
        }
        ContentArea.Children.Add(Card(panel));
        var year=new DateOnly(day.Year,1,1);
        var totals=db.Range<Interval>("focus",year,new(day.Year,12,31)).GroupBy(x=>DateOnly.FromDateTime(x.Start.LocalDateTime)).ToDictionary(x=>x.Key,x=>x.Sum(y=>y.Seconds));
        var grid=Stack(5,Text($"{day.Year} 年 · 活跃 {totals.Count} 天 · {Duration(totals.Values.Sum())}",18,"193936",true));
        for(int m=1;m<=12;m++)
        {
            var row=Row(3,Text($"{m:00} 月"));
            for(int d=1;d<=DateTime.DaysInMonth(day.Year,m);d++)
            {
                var date=new DateOnly(day.Year,m,d);
                var seconds=totals.GetValueOrDefault(date);
                var cell=new Border{Width=14,Height=14,CornerRadius=new(3),Background=Brush("13786C"),Opacity=.08+.92*Math.Min(1,seconds/7200)};
                ToolTipService.SetToolTip(cell,$"{date:M/d}  {Duration(seconds)}");
                cell.Tapped+=(_,_)=>{if(date<=Today){span=1;Go(2,date);}};
                row.Children.Add(cell);
            }
            grid.Children.Add(row);
        }
        ContentArea.Children.Add(Card(grid));
    }
    void ExchangePanel()
    {
        if(demo)return;
        var personal=new CheckBox{Content="包含日记和评分备注（明文）"};
        ContentArea.Children.Add(Card(Stack(10,Text("Android ↔ Windows · 手动交换",18,"193936",true),
            Text("导出全部任务和已结算轮次，含标题和目标进程。请妥善保管明文文件。导入仅新增，本机同 ID 内容优先。"),
            personal,Row(8,Btn("导出 JSON",()=>SaveFile(".json",new Exchange(db).Export(personal.IsChecked==true))),Btn("导入 JSON",ImportFile)))));
    }
    async void SaveFile(string extension,string content)
    {
        try{
            var picker=new FileSavePicker{SuggestedFileName="TimeFlow-"+Today.ToString("O")};
            WinRT.Interop.InitializeWithWindow.Initialize(picker,Handle);
            picker.FileTypeChoices.Add("TimeFlow",new List<string>{extension});
            var file=await picker.PickSaveFileAsync();
            if(file==null)return;
            await File.WriteAllTextAsync(file.Path,content,new System.Text.UTF8Encoding(extension==".csv"));
            Alert("文件已保存。");
        }catch(Exception e){Alert("导出失败 · "+e.Message);}
    }
    async void ImportFile()
    {
        var source=db;
        try{
            var picker=new FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker,Handle);
            picker.FileTypeFilter.Add(".json");
            var file=await picker.PickSingleFileAsync();
            if(file==null||source!=db)return;
            if(new FileInfo(file.Path).Length>20_000_000)throw new InvalidDataException();
            var data=await File.ReadAllTextAsync(file.Path);
            if(source!=db||demo)return;
            var count=new Exchange(db).Import(data);
            Go(4);Alert($"已新增 {count} 条，重复项保留本机版本。");
        }catch(Exception){Alert("导入失败，请检查文件格式与大小（最多 20 MB）。");}
    }
}
