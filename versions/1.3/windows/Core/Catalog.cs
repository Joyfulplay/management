namespace TimeFlow.Core;

public enum Recording { Normal, Excluded, Blocked }
public record Category(string Id, string Name, string Color, string? Parent = null);
public record Assignment(DateTimeOffset From, string Category);
public record Profile(string Process, string Name, string? Category, string[] Tags,
    Recording Policy = Recording.Normal, Assignment[]? Changes = null, string? Executable = null)
{
    public string? At(DateTimeOffset time) =>
        Changes?.LastOrDefault(x => x.From <= time)?.Category ?? Category;
}
public record CatalogState(Category[] Groups, Profile[] Apps, bool Automatic = true, bool ByApp = false);
public record AppUsage(string Process, double Seconds, DateTimeOffset Last, int Count, double Classified);

public sealed class Catalog
{
    public const string Unknown = "unknown";
    public static readonly Category Unassigned = new(Unknown,"未分类","95A6AB");
    static readonly (string Id,string Name,string Color,string Children)[] Defaults = [
        ("work","工作","168477","办公文档|编程开发|数据处理|沟通协作|会议|项目管理"),
        ("study","学习","5488D4","阅读|在线课程|查阅资料|语言学习|知识管理"),
        ("create","创作","946BD6","图像设计|视频剪辑|音乐制作|写作|三维建模"),
        ("fun","娱乐","ED9857","游戏|视频|音乐|直播|小说"),
        ("social","社交","DB759A","即时通讯|社交媒体|论坛社区"),
        ("life","生活","D5AC44","购物|出行|财务管理|生活服务"),
        ("tool","工具","43A6B5","AI 助手|文件管理|系统工具|远程控制"),
        ("web","浏览器","7081A9","综合浏览|网页应用")
    ];
    static IEnumerable<Category> Seed()
    {
        foreach(var (id,name,color,children) in Defaults)
        {
            yield return new(id,name,color);
            int i=0;
            foreach(var child in children.Split('|')) yield return new(id+(++i),child,color,id);
        }
    }

    // Stable IDs keep matches valid after a user renames a category.
    static readonly Dictionary<string,(string Name,string Id)> Known = BuildMatches();
    static Dictionary<string,(string,string)> BuildMatches()
    {
        Dictionary<string,(string,string)> result = new(StringComparer.OrdinalIgnoreCase);
        void Add(string id, string entries)
        {
            foreach(var e in entries.Split('|'))
            {
                var parts=e.Split('=',2);
                result[parts[0]]=(parts[^1],id);
            }
        }
        Add("work1","WINWORD=Microsoft Word|EXCEL=Microsoft Excel|POWERPNT=Microsoft PowerPoint|wps=WPS Office|et=WPS 表格|wpp=WPS 演示|OneNote");
        Add("work2","Code=Visual Studio Code|Code - Insiders=VS Code Insiders|devenv=Visual Studio|pycharm64=PyCharm|idea64=IntelliJ IDEA|GitHubDesktop=GitHub Desktop|Cursor|WebStorm64=WebStorm|WindowsTerminal=Windows Terminal|Windows Terminal|Rider64=Rider|studio64=Android Studio");
        Add("work4","Feishu=飞书|Lark|DingTalk=钉钉|WXWork=企业微信|Slack|OUTLOOK=Microsoft Outlook");
        Add("work5","wemeetapp=腾讯会议|Zoom|Teams=Microsoft Teams|ms-teams=Microsoft Teams");
        Add("study1","Kindle|AcroRd32=Acrobat Reader|SumatraPDF");
        Add("study5","Obsidian|Notion|Zotero");
        Add("create1","Photoshop=Adobe Photoshop|Illustrator=Adobe Illustrator|Figma|SketchBook|Krita|Inkscape");
        Add("create2","Adobe Premiere Pro|Resolve=DaVinci Resolve|JianyingPro=剪映|CapCut");
        Add("create5","Blender|Cinema 4D");
        Add("fun1","Steam|steamwebhelper=Steam 界面|EpicGamesLauncher=Epic Games|WeGame");
        Add("fun2","bilibili=哔哩哔哩|PotPlayerMini64=PotPlayer|vlc=VLC");
        Add("fun3","cloudmusic=网易云音乐|QQMusic=QQ音乐|Spotify|音乐");
        Add("social1","WeChat=微信|Weixin=微信|微信|QQ|Telegram|Discord|WhatsApp");
        Add("web","chrome=Google Chrome|msedge=Microsoft Edge|Edge=Microsoft Edge|firefox=Firefox|Brave|Opera|Vivaldi|Arc");
        Add("tool1","ChatGPT|Claude|DeepSeek|Codex");
        Add("tool2","explorer=文件资源管理器|Everything|7zFM=7-Zip");
        Add("tool3","Taskmgr=任务管理器|SystemSettings=Windows 设置|Snipaste|PowerToys|notepad=记事本|TimeFlow|SnippingTool=截图工具");
        Add("tool4","mstsc=远程桌面|AnyDesk|TeamViewer|SunloginClient=向日葵");
        return result;
    }

    readonly Store db;
    readonly Dictionary<string,Profile> apps = new(StringComparer.OrdinalIgnoreCase);
    public CatalogState State {get; private set;}
    public IEnumerable<Profile> Apps => apps.Values;
    public Catalog(Store store)
    {
        db=store;
        State=db.Read<CatalogState>("catalog").FirstOrDefault() ?? new(Seed().ToArray(),[]);
        foreach(var app in State.Apps) apps[app.Process]=app;
        foreach(var key in db.ActivityProcesses()) Get(key);
    }
    public Profile Get(string process)
    {
        if(apps.TryGetValue(process,out var p)) return p;
        var name=Known.TryGetValue(process,out var match)?match.Name:process;
        return apps[process]=new(process,name,null,[]);
    }
    public Category Find(string? id)=>State.Groups.FirstOrDefault(g=>g.Id==id)??Unassigned;
    public Category Resolve(Profile p, DateTimeOffset? time=null)
    {
        var id=p.At(time??DateTimeOffset.MaxValue);
        if(id==null && State.Automatic && Known.TryGetValue(p.Process,out var match)) id=match.Id;
        return Find(id);
    }
    public Category Parent(Category g)=>g.Parent==null?g:Find(g.Parent);
    public string Label(Category g)=>g.Parent==null?g.Name:Parent(g).Name+" / "+g.Name;
    public IEnumerable<Category> Ordered()
    {
        yield return Unassigned;
        foreach(var g in State.Groups.Where(g=>g.Parent==null))
        {
            yield return g;
            foreach(var child in State.Groups.Where(x=>x.Parent==g.Id)) yield return child;
        }
    }
    // A single local SQLite row commits a bulk edit atomically. Never enqueue local paths for sync.
    void Commit(CatalogState next)
    {
        db.Save("catalog","local",DateOnly.MinValue,next,false);
        State=next;
        apps.Clear();
        foreach(var p in State.Apps) apps[p.Process]=p;
    }
    public void Options(bool automatic,bool byApp) =>
        Commit(State with {Automatic=automatic, ByApp=byApp, Apps=apps.Values.ToArray()});
    public void SaveGroup(Category g)
    {
        g=g with {Name=g.Name.Trim(),Color=g.Color.Trim().TrimStart('#').ToUpperInvariant()};
        if(g.Name.Length is 0 or >32 || g.Name=="未分类" || g.Id==Unknown ||
            g.Color.Length!=6 || !g.Color.All(Uri.IsHexDigit)) throw new ArgumentException("请输入分类名称和六位颜色值。");
        if(g.Parent!=null && (g.Id==g.Parent || !State.Groups.Any(x=>x.Id==g.Parent && x.Parent==null)
            || State.Groups.Any(x=>x.Parent==g.Id))) throw new ArgumentException("只支持两级分类。");
        if(State.Groups.Any(x=>x.Id!=g.Id && x.Parent==g.Parent && x.Name.Equals(g.Name,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("同一级下已有这个名称。");
        var groups=State.Groups.Any(x=>x.Id==g.Id)
            ?State.Groups.Select(x=>x.Id==g.Id?g:x).ToArray():[..State.Groups,g];
        Commit(State with {Groups=groups,Apps=apps.Values.ToArray()});
    }
    public void DeleteGroup(string id)
    {
        if(id==Unknown || State.Groups.Any(x=>x.Parent==id)) throw new ArgumentException("请先移动或删除子分类。");
        Commit(State with {Groups=State.Groups.Where(x=>x.Id!=id).ToArray(),Apps=apps.Values.ToArray()});
    }
    public static string[] Tags(IEnumerable<string> tags)=>tags.Select(t=>t.Trim().TrimStart('#').Trim())
        .Where(t=>t.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public void Edit(IEnumerable<string> processes, Func<Profile,Profile> change)
    {
        var keys=processes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var next=apps.Values.Select(p=>keys.Contains(p.Process)?change(p):p).ToArray();
        Commit(State with {Apps=next});
    }
    public static Profile Assign(Profile p,string? id,DateTimeOffset? from=null) =>
        from is {} date && id!=null
            ? p with {Changes=[..(p.Changes??[]).Where(x=>x.From<date),new(date,id)]}
            : p with {Category=id,Changes=null};
    public bool Included(Interval i)=>Get(i.Title).Policy==Recording.Normal;
    public List<AnnualUsage> Annual(DateOnly through)
    {
        var reports=new Dictionary<string,AnnualUsage>(StringComparer.OrdinalIgnoreCase);
        foreach(var row in db.ActivityRange(new(through.Year,1,1),through))
        {
            if(!Included(row) || row.Seconds<=0)continue;
            var app=Get(row.Title);
            if(!reports.TryGetValue(app.Process,out var report))
                reports[app.Process]=report=new AnnualUsage(app);
            report.Add(row);
        }
        return reports.Values.OrderByDescending(r=>r.Seconds).ThenBy(r=>r.App.Name).ToList();
    }

    public List<AppUsage> Summary(DateOnly? from)
    {
        var totals=new Dictionary<string,AppUsage>(StringComparer.OrdinalIgnoreCase);
        var sessions=new HashSet<(string,string)>();
        foreach(var row in db.ActivityRange(from))
        {
            var p=Get(row.Title);
            var prev=totals.GetValueOrDefault(p.Process)??new AppUsage(p.Process,0,DateTimeOffset.MinValue,0,0);
            totals[p.Process]=new(p.Process,prev.Seconds+row.Seconds,prev.Last>row.End?prev.Last:row.End,
                prev.Count+(sessions.Add((p.Process,row.Id))?1:0),prev.Classified+(Resolve(p,row.Start).Id==Unknown?0:row.Seconds));
        }
        return apps.Values.Select(p=>totals.GetValueOrDefault(p.Process)??new AppUsage(p.Process,0,DateTimeOffset.MinValue,0,0)).ToList();
    }
}
