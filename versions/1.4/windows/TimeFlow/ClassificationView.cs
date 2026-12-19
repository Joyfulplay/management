using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using TimeFlow.Core;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace TimeFlow;

public sealed partial class MainWindow
{
    static readonly string[] Policies=["正常记录","排除统计","禁止记录"];
    readonly Dictionary<string,BitmapImage> iconCache=new();
    readonly TextBlock badge=Text("",12,"14786E",true);
    readonly HashSet<string> selected=new(StringComparer.OrdinalIgnoreCase);
    int range=1,sort,policyFilter;
    string search="",filter="";
    bool managing,dialogOpen;
    List<AppUsage> stats=[];

    void UpdateBadge()
    {
        int count=catalog.Apps.Count(p=>p.Policy==Recording.Normal && catalog.Resolve(p).Id==Catalog.Unknown);
        badge.Text=count==0?"":count.ToString();
        var panel=(StackPanel)nav[5].Content;
        if(badge.Parent==null)panel.Children.Add(badge);
    }
    static ComboBox Choice(IEnumerable<string> values,int index=0,string? header=null)
    {
        var combo=new ComboBox{ItemsSource=values.ToArray(),SelectedIndex=index,HorizontalAlignment=HorizontalAlignment.Stretch};
        if(header!=null)combo.Header=header;
        return combo;
    }
    static Border Dot(string color)=>new(){Background=Brush(color),Width=10,Height=10,CornerRadius=new(5)};
    static TextBlock Short(string value,double size=14,string color="193536",bool bold=false)
    {
        var t=Text(value,size,color,bold);
        t.MaxLines=1;t.TextTrimming=TextTrimming.CharacterEllipsis;
        ToolTipService.SetToolTip(t,value);
        return t;
    }
    static Grid Columns(string widths,params FrameworkElement[] items)
    {
        var g=new Grid{ColumnSpacing=10};
        foreach(var w in widths.Split(' '))
            g.ColumnDefinitions.Add(new(){Width=w=="a"?GridLength.Auto:w.EndsWith('*')
                ?new GridLength(int.Parse(w[..^1]),GridUnitType.Star):new GridLength(int.Parse(w))});
        for(int i=0;i<items.Length;i++){Grid.SetColumn(items[i],i);g.Children.Add(items[i]);}
        return g;
    }
    void Classification()
    {
        selected.Clear();
        var header=Row(8,Btn("软件管理",()=>{managing=false;Go(5);},!managing),
            Btn("分类管理",()=>{managing=true;Go(5);},managing));
        ContentArea.Children.Add(Pair(header,Btn("＋  新建分类",()=>EditGroup(null))));
        if(managing){GroupList();return;}
        var periods=Choice(["今天","近 30 天","近 7 天","全部时间"],range);
        periods.SelectionChanged+=(_,_)=>{if(periods.SelectedIndex>=0){range=periods.SelectedIndex;Go(5);}};
        var since=range switch {0=>Today,1=>Today.AddDays(-29),2=>Today.AddDays(-6),_=>(DateOnly?)null};
        stats=catalog.Summary(since);
        var included=stats.Where(s=>catalog.Get(s.Process).Policy==Recording.Normal).ToList();
        var total=included.Sum(s=>s.Seconds);
        var unclassified=included.Count(s=>catalog.Resolve(catalog.Get(s.Process)).Id==Catalog.Unknown);
        var coverage=total>0?(included.Sum(s=>s.Classified)/total).ToString("P1"):"—";
        StackPanel Metric(string name,string value)=>Stack(4,Text(name,13,"587472"),Text(value,22,"136D64",true));
        ContentArea.Children.Add(Card(Columns("1* 1* 1* a",Metric("已发现软件",stats.Count.ToString()),
            Metric("待归类",unclassified.ToString()),Metric("时间归类率",coverage),periods)));

        var query=new TextBox{PlaceholderText="搜索软件、进程或标签",Text=search};
        var groups=catalog.Ordered().ToList();
        var category=Choice(new[]{"全部分类"}.Concat(groups.Select(catalog.Label)),groups.FindIndex(g=>g.Id==filter)+1);
        var order=Choice(["时长优先","最近使用","软件名称","使用次数"],sort);
        var mode=Choice(["全部状态",..Policies],policyFilter);
        var rows=Stack(8);
        var all=new CheckBox{Content="全选",MinWidth=65};
        var bulk=Btn("批量编辑",()=>EditApps(selected.ToArray()),true);
        var count=Text("",13,"577071");
        var more=Btn("显示更多",()=>{});
        var automatic=new ToggleSwitch{OnContent="自动归类",OffContent="手动归类",IsOn=catalog.State.Automatic};
        automatic.Toggled+=(_,_)=>{
            if(automatic.IsOn==catalog.State.Automatic)return;
            if(!SaveCatalog(()=>catalog.Options(automatic.IsOn,catalog.State.ByApp))){automatic.IsOn=catalog.State.Automatic;return;}
            Go(5);
        };
        var tools=Columns("a 1* a a a",all,count,automatic,Btn("刷新",()=>Go(5)),bulk);
        ContentArea.Children.Add(Card(Stack(12,Columns("4* 3* 2* 2*",query,category,mode,order),tools,rows,more)));
        List<AppUsage> results=[];
        int limit=30;
        bool updating=false;
        void Selection()
        {
            updating=true;
            all.IsEnabled=results.Count>0;
            all.IsChecked=results.Count>0 && selected.Count==results.Count;
            bulk.IsEnabled=selected.Count>0;
            count.Text=selected.Count==0?$"共 {results.Count} 项":$"已选 {selected.Count} / {results.Count}";
            updating=false;
        }
        void Render()
        {
            rows.Children.Clear();
            foreach(var s in results.Take(limit))
            {
                var p=catalog.Get(s.Process);
                var group=catalog.Resolve(p);
                var check=new CheckBox{MinWidth=30,Width=30,IsChecked=selected.Contains(p.Process)};
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(check,"选择 "+p.Name);
                check.Click+=(_,_)=>{if(check.IsChecked==true)selected.Add(p.Process);else selected.Remove(p.Process);Selection();};
                var detail=p.Policy==Recording.Normal?p.Process:Policies[(int)p.Policy]+" · "+p.Process;
                var label=Stack(1,Short(p.Name,14,"193536",true),Short(detail,12,"6B8380"));
                var groupButton=Btn("",()=>{});
                groupButton.Click+=(_,_)=>QuickCategory(p,groupButton);
                ToolTipService.SetToolTip(groupButton,"快速归类将应用于全部历史及未来记录");
                groupButton.Padding=new(9,6,9,6);
                groupButton.HorizontalAlignment=HorizontalAlignment.Stretch;
                groupButton.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                groupButton.Content=Columns("a 1* a",Dot(group.Color),Short(catalog.Label(group),13),Text("⌄",12));
                var tags=Short(p.Tags.Length==0?"＋ 标签":"#"+string.Join("  #",p.Tags),13,"477875");
                tags.Tapped+=(_,_)=>EditApps([p.Process]);
                var time=Text(Duration(s.Seconds),13,"365D5A");
                ToolTipService.SetToolTip(time,$"{s.Count} 个时段"+(s.Count>0?$" · 最近 {s.Last.LocalDateTime:g}":""));
                rows.Children.Add(new Border{BorderThickness=new(0,1,0,0),BorderBrush=Brush("EAF0EF"),Padding=new(0,9,0,1),
                    Child=Columns("30 28 5* 5* 3* 84 a",check,IconFor(p),label,groupButton,tags,time,Btn("编辑",()=>EditApps([p.Process])))});
            }
            if(results.Count==0)rows.Children.Add(Text(stats.Count==0?"还没有软件记录。开启自动记录后，使用过的软件会出现在这里。":"没有匹配的软件，请调整筛选条件。",14,"617D79"));
            more.Visibility=results.Count>limit?Visibility.Visible:Visibility.Collapsed;
            Selection();
        }
        void Apply()
        {
            selected.Clear();limit=30;
            var found=stats.Where(s=>{
                var p=catalog.Get(s.Process);
                var g=catalog.Resolve(p);
                return (filter=="" || g.Id==filter || g.Parent==filter)
                    && (policyFilter==0 || (int)p.Policy==policyFilter-1)
                    && (search.Length==0 || $"{p.Name} {p.Process} {string.Join(" ",p.Tags)}".Contains(search,StringComparison.OrdinalIgnoreCase));
            });
            results=(sort switch {1=>found.OrderByDescending(x=>x.Last),2=>found.OrderBy(x=>catalog.Get(x.Process).Name),
                3=>found.OrderByDescending(x=>x.Count),_=>found.OrderByDescending(x=>x.Seconds)}).ToList();
            Render();
        }
        all.Click+=(_,_)=>{
            if(updating)return;
            selected.Clear();
            if(all.IsChecked==true)selected.UnionWith(results.Select(x=>x.Process));
            Render();
        };
        query.TextChanged+=(_,_)=>{search=query.Text.Trim();Apply();};
        category.SelectionChanged+=(_,_)=>{filter=category.SelectedIndex>0?groups[category.SelectedIndex-1].Id:"";Apply();};
        order.SelectionChanged+=(_,_)=>{if(order.SelectedIndex>=0){sort=order.SelectedIndex;Apply();}};
        mode.SelectionChanged+=(_,_)=>{if(mode.SelectedIndex>=0){policyFilter=mode.SelectedIndex;Apply();}};
        more.Click+=(_,_)=>{limit+=30;Render();};
        Apply();
    }

    Grid IconFor(Profile p)
    {
        var grid=new Grid{Width=26,Height=26};
        grid.Children.Add(new FontIcon{Glyph="\uECAA",FontSize=20,Foreground=Brush("67918B")});
        if(p.Executable is {} path)LoadIcon(grid,path);
        return grid;
    }
    async void LoadIcon(Grid grid,string path)
    {
        try
        {
            if(!iconCache.TryGetValue(path,out var icon))
            {
                var file=await StorageFile.GetFileFromPathAsync(path);
                using var thumb=await file.GetThumbnailAsync(ThumbnailMode.SingleItem,48);
                if(thumb==null)return;
                icon=new BitmapImage();
                await icon.SetSourceAsync(thumb);
                iconCache[path]=icon;
            }
            grid.Children.Clear();
            grid.Children.Add(new Image{Source=icon});
        }
        catch(Exception){ /* A missing or protected executable keeps its fallback glyph. */ }
    }
}
