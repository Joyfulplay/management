using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TimeFlow.Core;
using Windows.UI;
using System.Globalization;

namespace TimeFlow;
public sealed partial class MainWindow : Window
{
    static DateOnly Today=>DateOnly.FromDateTime(DateTime.Today);
    static readonly string[] Pages=["概览","时间轴","专注","日记","设置","归类","使用统计"];
    static readonly string[] Icons=["\uE80F","\uE81C","\uE916","\uE8F1","\uE713","\uE8EC","\uE9D2"];
    static readonly string[] Colors=["168477","F09964","7598D9","A592C7","D3AD55","9DB6B6"];
    readonly string folder=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TimeFlow 1.5");
    Store db=null!;
    History usage=null!;
    Diary diary=null!;
    Focus focus=null!;
    Catalog catalog=null!;
    ActivityTracker tracker=null!;
    readonly DispatcherTimer tick=new(){Interval=TimeSpan.FromSeconds(1)};
    DateOnly day=Today, lastToday=Today;
    DateTimeOffset sampleDue;
    int page;
    bool demo,tracking;
    TextBlock? clock;
    readonly List<Button> nav=[];
    public MainWindow()
    {
        InitializeComponent();
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        if (Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
        {
            var bar = AppWindow.TitleBar;
            var background = ((SolidColorBrush)FrameBox.Background).Color;
            bar.BackgroundColor = bar.InactiveBackgroundColor = background;
            bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = background;
            bar.ForegroundColor = bar.ButtonForegroundColor = ((SolidColorBrush)Heading.Foreground).Color;
            bar.InactiveForegroundColor = bar.ButtonInactiveForegroundColor = ((SolidColorBrush)Status.Foreground).Color;
        }
        AppWindow.Resize(new(1170,855));
        FrameBox.SizeChanged+=(_,e)=>{
            double scale=Math.Min(1,Math.Min(e.NewSize.Width/1040,Math.Max(.73,e.NewSize.Height/730)));
            if(scale<=0)return;
            Root.Width=e.NewSize.Width/scale;
            Root.Height=e.NewSize.Height/scale;
            Rail.Width=184;
            Body.Width=Math.Max(650,Root.Width-Rail.Width-60);
        };
        for(int i=0;i<Pages.Length;i++)
        {
            int index=i;
            var b=Btn("",()=>Go(index));
            b.HorizontalAlignment=HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.BorderThickness=new(0);
            b.Padding=new(15,12,0,12);
            b.Content=Row(13,new FontIcon{Glyph=Icons[i],FontSize=17},new TextBlock{Text=Pages[i],FontSize=15});
            nav.Add(b);
            (i==4?Footer:Menu).Children.Add(b);
        }
        Menu.Children.Remove(nav[5]);
        Menu.Children.Insert(2,nav[5]);
        Menu.Children.Remove(nav[6]);
        Menu.Children.Insert(2,nav[6]);
        Open(Environment.GetCommandLineArgs().Contains("--check-ui"));
        tick.Tick+=(_,_)=>Pulse();
        tick.Start();
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Preferences);
            stayInTray = key?.GetValue("StayInTray") is not 0;
        }
        catch (Exception e) when (AccessError(e)) { Alert("无法读取关闭设置，默认驻留托盘。"); }
        tray = new TrayIcon(Handle, choice => DispatcherQueue.TryEnqueue(() => TrayCommand(choice)),
            () => demo ? null : tracking ? "暂停记录" : "开启记录");
        AppWindow.Closing += OnClosing;
        Closed+=(_,_)=>{StopLan();tray.Dispose();tick.Stop();Flush();db.Dispose();};
    }
    void Open(bool preview)
    {
        reportProcess=null;
        reportYear=Today.Year;
        demo=preview;
        if(!preview)Directory.CreateDirectory(folder);
        db=new(preview?":memory:":System.IO.Path.Combine(folder,"timeflow.db"));
        diary=new(db);
        usage=new(db,"activity");

        focus=new(db);
        tracking=db.Read<bool>("tracking").FirstOrDefault();
        Mode.Content=demo?"退出示例":"预览示例数据";
        Status.Text=demo?"示例 · 不写入本机":"仅保存在本机";
        if(demo)Seed();
        catalog=new(db);
        tracker=new(usage,catalog);
        UpdateBadge();
        StartLan();
        Go(0,Today);
    }
    public void CheckPages()
    {
        if(!demo)throw new InvalidOperationException();
        foreach(int index in new[]{0,1,2,3,4,5,6})Go(index,Today);
        Start("界面检查",25);
        focus.Toggle(DateTimeOffset.Now);
        Go(2);
        focus.Finish(DateTimeOffset.Now);
        Go(2);
        Quit();
    }
    void ChangeMode(object sender,RoutedEventArgs args)
    {
        if(!Flush())return;
        StopLan();db.Dispose();
        activeNote=null;
        Open(!demo);
    }
    void Seed()
    {
        var morning=DateTime.Today.AddHours(8);
        string[] names=["Code","Edge","Windows Terminal","微信","Obsidian","音乐"];
        int[] lengths=[52,18,22,8,26,12,49,30,15,9,8,5,35,11,7,6];
        for(int i=0;i<lengths.Length;i++)
        {
            var end=morning.AddMinutes(lengths[i]);
            usage.Record(new(Guid.NewGuid().ToString(),names[i%6],morning,end));
            morning=end.AddMinutes(i==7?68:3);
        }
        foreach(int hour in new[]{8,10,14})
        {
            var start=DateTime.Today.AddHours(hour);
            focus.Start("阅读与整理",25,start);
            if(hour==10)focus.Interrupt(start.AddMinutes(3),"消息");
            focus.Finish(start.AddMinutes(hour==14?12:25));
            focus.Rest(start.AddMinutes(25),true);
        }
        db.Save("phoneDay",Today.ToString("O"),Today,new UsageDay(Today.ToString("O"),new(){{"阅读",1800000}},new(2100000,8,7,false)),false);
        var taskId=Guid.NewGuid().ToString();
        db.Save("task",taskId,Today,new WorkItem(taskId,"整理笔记","学习",25,2,"",false,Today),false);
        diary.Save(new("demo",Today,"上午整理了读书笔记。下午想留一段完整的时间，去图书馆把剩下的两章读完。",DateTimeOffset.Now));
    }
    void Pulse()
    {
        var now=DateTimeOffset.Now;
        if(dirty && now>=saveDue)Flush();
        if(lastToday!=Today)
        {
            Picker.MaxDate=DateTimeOffset.Now;
            if(day==lastToday && editor==null)Go(page,Today);
            lastToday=Today;
        }
        if(tracking && now>=sampleDue)
        {
            sampleDue=now.AddSeconds(5);
            try{tracker.Sample(now);UpdateBadge();}
            catch(Microsoft.Data.Sqlite.SqliteException){tracking=false;Alert("记录写入失败，请检查磁盘空间。");}
            if(page<2 && day==Today)RefreshUsage();
        }
        if(focus.Current is {} s)
        {
            tray.UpdateTip((s.Rest?"休息 ":"专注 ")+Remaining(s));
            if(s.Held==null && now>=s.Due)
            {
                focus.Finish(now);
                if(page is 0 or 1 or 2)Go(page);
                var msg=s.Rest?"休息结束，可以开始下一轮。":"专注完成，休息一下吧。";
                Alert(msg);
                if(focus.Plan.Notify)tray.Notify(msg,focus.Plan.Sound);
            }
            else if(clock!=null)clock.Text=Remaining(s);
        }
        else tray.UpdateTip("TimeFlow");
    }
    void Alert(string message){Info.Message=message; Info.IsOpen=true;}
    void Prev(object s,RoutedEventArgs e)=>Go(page,day.AddDays(-1));
    void Next(object s,RoutedEventArgs e)=>Go(page,day.AddDays(1));
    void TodayClick(object s,RoutedEventArgs e)=>Go(page,Today);
    void Pick(CalendarDatePicker s,CalendarDatePickerDateChangedEventArgs e)
    {
        if(e.NewDate is {} date && DateOnly.FromDateTime(date.Date)!=day)Go(page,DateOnly.FromDateTime(date.Date));
    }
    void Go(int index,DateOnly? target=null)
    {
        if(!Flush())return;
        if(target!=null && target!=day)activeNote=null;
        day=target??day;
        page=index;
        editor=null;noteList=null;clock=null;Info.IsOpen=false;
        ContentArea.Children.Clear();HeroActions.Children.Clear();
        Heading.Text=(page==0?(day==Today?"今日概览":"每日概览"):Pages[page])+(demo?"   ·   示例":"");
        Hero.Visibility=page==0?Visibility.Visible:Visibility.Collapsed;
        Dates.Visibility=page is 4 or 5 or 6?Visibility.Collapsed:Visibility.Visible;
        Picker.MaxDate=DateTimeOffset.Now;
        Picker.Date=day.ToDateTime(TimeOnly.MinValue);
        NextButton.IsEnabled=day<Today;
        for(int i=0;i<nav.Count;i++){
            nav[i].Background=Brush(i==page?"DDF2EC":"FDFEFE");
            nav[i].Foreground=Brush(i==page?"0D7364":"506164");
        }
        Scroll.ChangeView(0,0,null,true);
        switch(page)
        {
            case 0: Overview();break;
            case 1: Timeline();break;
            case 2: FocusPage();break;
            case 3: Journal();break;
            case 4: Settings();break;
            case 5: Classification();break;
            case 6: Statistics();break;
        }
    }
    static SolidColorBrush Brush(string hex)
    {
        var n=Convert.ToUInt32(hex,16);
        return new(Color.FromArgb(255,(byte)(n>>16),(byte)(n>>8),(byte)n));
    }
    static TextBlock Text(string value,double size=14,string color="193536",bool bold=false)=>new(){
        Text=value,FontSize=size,Foreground=Brush(color),TextWrapping=TextWrapping.Wrap,
        FontWeight=bold?Microsoft.UI.Text.FontWeights.SemiBold:Microsoft.UI.Text.FontWeights.Normal,
        VerticalAlignment=VerticalAlignment.Center};
    static StackPanel Stack(double gap,params UIElement[] elements)
    {
        var box=new StackPanel{Spacing=gap};
        foreach(var item in elements)box.Children.Add(item);
        return box;
    }
    static StackPanel Row(double gap,params UIElement[] elements)
    {var box=Stack(gap,elements);box.Orientation=Orientation.Horizontal;return box;}
    static Grid Pair(FrameworkElement left,FrameworkElement right,bool equal=false)
    {
        var grid=new Grid{ColumnSpacing=14};
        grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        grid.ColumnDefinitions.Add(new(){Width=equal?new(1,GridUnitType.Star):GridLength.Auto});
        Grid.SetColumn(right,1);grid.Children.Add(left);grid.Children.Add(right);return grid;
    }
    static Border Card(UIElement child)=>new(){Background=Brush("FFFFFF"),BorderBrush=Brush("E1E8E7"),BorderThickness=new(1),
        CornerRadius=new(15),Padding=new(20,17,20,18),Child=child};
    static Button Btn(string label,Action click,bool primary=false)
    {
        var b=new Button{Content=label,CornerRadius=new(8),Padding=new(14,8,14,8),
            Background=Brush(primary?"14796C":"F2F6F5"),Foreground=Brush(primary?"FFFFFF":"235A54"),BorderThickness=new(0)};
        b.Click+=(_,_)=>click();
        return b;
    }
    static string Duration(double seconds)
    {
        var t=TimeSpan.FromSeconds(seconds);
        return seconds<60?$"{t.Seconds} 秒":seconds<3600?$"{t.Minutes} 分钟":$"{(int)t.TotalHours} 小时 {t.Minutes} 分钟";
    }
}
