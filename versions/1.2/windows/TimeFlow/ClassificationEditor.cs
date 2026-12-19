using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;

namespace TimeFlow;

public sealed partial class MainWindow
{
    bool SaveCatalog(Action action)
    {
        try { action();UpdateBadge();return true; }
        catch(Microsoft.Data.Sqlite.SqliteException){Alert("无法保存归类，请检查磁盘空间。");return false;}
    }
    async void Editor(string title,FrameworkElement body,Action apply,string confirm="保存")
    {
        if(dialogOpen)return;
        dialogOpen=true;
        var error=Text("",13,"A53737");
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title=title,RequestedTheme=ElementTheme.Light,
            Content=Stack(8,body,error),PrimaryButtonText=confirm,CloseButtonText="取消"};
        dialog.PrimaryButtonClick+=(_,e)=>{
            try {apply();}
            catch(ArgumentException ex){error.Text=ex.Message;e.Cancel=true;}
            catch(Microsoft.Data.Sqlite.SqliteException){error.Text="无法保存，请检查磁盘空间。";e.Cancel=true;}
        };
        try
        {
            if(await dialog.ShowAsync()==ContentDialogResult.Primary)
            {
                UpdateBadge();
                if(page==5)Go(5);
                else if(page<2)RefreshUsage();
            }
        }
        finally {dialogOpen=false;}
    }
    void QuickCategory(Profile p,Button anchor)
    {
        var menu=new MenuFlyout();
        void Add(IList<MenuFlyoutItemBase> list,string text,string? id)
        {
            var item=new MenuFlyoutItem{Text=text};
            item.Click+=(_,_)=>{
                if(SaveCatalog(()=>catalog.Edit([p.Process],x=>Catalog.Assign(x,id))))
                {tracker.Stop();Go(5);}
            };
            list.Add(item);
        }
        Add(menu.Items,"恢复自动匹配",null);
        Add(menu.Items,"未分类",Catalog.Unknown);
        foreach(var root in catalog.State.Groups.Where(g=>g.Parent==null))
        {
            var sub=new MenuFlyoutSubItem{Text=root.Name};
            Add(sub.Items,root.Name,root.Id);
            foreach(var child in catalog.State.Groups.Where(g=>g.Parent==root.Id))Add(sub.Items,child.Name,child.Id);
            menu.Items.Add(sub);
        }
        var custom=new MenuFlyoutItem{Text="仅今后生效或编辑标签…"};
        custom.Click+=(_,_)=>EditApps([p.Process]);
        menu.Items.Add(custom);
        menu.ShowAt(anchor);
    }

    void EditApps(string[] keys)
    {
        if(keys.Length==0)return;
        var one=keys.Length==1?catalog.Get(keys[0]):null;
        var name=new TextBox{Header="显示名称",Text=one?.Name??"",MaxLength=100};
        var groups=catalog.Ordered().ToList();
        var group=Choice(new[]{"保持原分类","恢复自动匹配"}.Concat(groups.Select(catalog.Label)),0,
            one==null?"分类":"当前分类 · "+catalog.Label(catalog.Resolve(one)));
        var future=new CheckBox{Content="分类仅对今后的记录生效",IsEnabled=false};
        group.SelectionChanged+=(_,_)=>{future.IsEnabled=group.SelectedIndex>=2;if(!future.IsEnabled)future.IsChecked=false;};
        var tags=new TextBox{Header="标签（逗号分隔）",Text=one==null?"":string.Join("，",one.Tags),PlaceholderText="例如 Python，个人项目"};
        var method=Choice(["追加标签","移除标签","替换全部标签"],0,"批量标签操作");
        var policy=Choice(new[]{"保持原策略"}.Concat(Policies),one==null?0:(int)one.Policy+1,"记录策略");
        var panel=Stack(9);
        if(one!=null)panel.Children.Add(name);
        panel.Children.Add(group);panel.Children.Add(future);
        if(one==null)panel.Children.Add(method);
        panel.Children.Add(tags);panel.Children.Add(policy);
        panel.Children.Add(Text("默认归类影响历史及未来。排除统计会继续采集；禁止记录会停止后续采集。两者均隐藏已有时长，恢复正常后可重新查看。",12,"597472"));
        Editor(one?.Process??$"批量编辑 · {keys.Length} 个软件",panel,()=>{
            if(one!=null && string.IsNullOrWhiteSpace(name.Text))throw new ArgumentException("显示名称不能为空。");
            var changes=Catalog.Tags(tags.Text.Split([',','，','、',';','；']));
            var now=DateTimeOffset.Now;
            catalog.Edit(keys,p=>{
                var next=group.SelectedIndex switch {0=>p,1=>Catalog.Assign(p,null),
                    _=>Catalog.Assign(p,groups[group.SelectedIndex-2].Id,future.IsChecked==true?now:null)};
                var labels=one!=null || method.SelectedIndex==2?changes:
                    method.SelectedIndex==0?Catalog.Tags(p.Tags.Concat(changes)):
                    p.Tags.Except(changes,StringComparer.OrdinalIgnoreCase).ToArray();
                return next with {Name=one==null?p.Name:name.Text.Trim(),Tags=labels,
                    Policy=policy.SelectedIndex==0?p.Policy:(Recording)(policy.SelectedIndex-1)};
            });
            tracker.Stop();
        });
    }
    void GroupList()
    {
        var counts=catalog.Apps.GroupBy(p=>catalog.Resolve(p).Id).ToDictionary(x=>x.Key,x=>x.Count());
        foreach(var top in catalog.State.Groups.Where(g=>g.Parent==null))
        {
            var children=catalog.State.Groups.Where(x=>x.Parent==top.Id).ToList();
            var box=Stack(10);
            foreach(var g in new[]{top}.Concat(children))
            {
                var count=counts.GetValueOrDefault(g.Id);
                if(g==top)count+=children.Sum(c=>counts.GetValueOrDefault(c.Id));
                var actions=Row(6);
                if(g==top)actions.Children.Add(Btn("＋ 子分类",()=>EditGroup(null,top)));
                actions.Children.Add(Btn("编辑",()=>EditGroup(g)));
                if(g!=top||children.Count==0)
                    actions.Children.Add(Btn("删除",()=>Editor("删除「"+g.Name+"」",Text("关联软件将退回未分类。原始时间记录会保留。"),()=>{
                        catalog.DeleteGroup(g.Id);if(filter==g.Id)filter="";
                    },"删除")));
                var line=Columns("a 1* a a",Dot(g.Color),Short(g.Name,g==top?17:14,"214845",g==top),
                    Text($"{count} 个软件",13,"67807C"),actions);
                line.Margin=new(g==top?0:24,0,0,0);
                box.Children.Add(line);
            }
            ContentArea.Children.Add(Card(box));
        }
    }
    void EditGroup(Category? g,Category? parent=null)
    {
        var roots=catalog.State.Groups.Where(x=>x.Parent==null && x.Id!=g?.Id).ToList();
        var level=Choice(new[]{"一级分类"}.Concat(roots.Select(x=>x.Name)),roots.FindIndex(x=>x.Id==(parent?.Id??g?.Parent))+1,"所属分类");
        level.IsEnabled=g==null || !catalog.State.Groups.Any(x=>x.Parent==g.Id);
        var name=new TextBox{Header="分类名称",Text=g?.Name??"",MaxLength=32};
        var color=new TextBox{Header="颜色 · HEX",Text=g?.Color??parent?.Color??"168477",MaxLength=7};
        var palette=Row(7);
        foreach(var hex in new[]{"168477","5488D4","946BD6","ED9857","DB759A","D5AC44","43A6B5","7081A9"})
        {
            var b=Btn("",()=>color.Text=hex);
            b.Width=30;b.Height=30;b.Padding=new(0);b.Background=Brush(hex);
            ToolTipService.SetToolTip(b,"#"+hex);
            palette.Children.Add(b);
        }
        Editor(g==null?"新建分类":"编辑分类",Stack(12,name,level,color,palette),()=>{
            var id=g?.Id??Guid.NewGuid().ToString("N");
            catalog.SaveGroup(new(id,name.Text,color.Text,level.SelectedIndex==0?null:roots[level.SelectedIndex-1].Id));
            managing=true;
        });
    }
}
