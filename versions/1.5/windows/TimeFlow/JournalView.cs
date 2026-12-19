using Microsoft.UI.Xaml.Controls;
using TimeFlow.Core;

namespace TimeFlow;
public sealed partial class MainWindow
{
    StackPanel? noteList;
    Note? activeNote;
    TextBox? editor;
    TextBlock? saved;
    bool dirty;
    DateTimeOffset saveDue;
    bool Flush()
    {
        if(!dirty || editor==null || activeNote==null)return true;
        var next=activeNote with {Body=editor.Text,Edited=DateTimeOffset.Now};
        try
        {
            diary.Save(next);
            activeNote=next;
            dirty=false;
            RefreshNotes();
            saved!.Text=demo?"已保存到示例":$"本机已保存  {next.Edited:HH:mm:ss}";
            return true;
        }
        catch(Microsoft.Data.Sqlite.SqliteException)
        {
            saved!.Text="保存失败，请先复制正文";
            saveDue=DateTimeOffset.Now.AddSeconds(5);
            return false;
        }
    }
    void SelectNote(Note? note)
    {
        if(!Flush())return;
        activeNote=note??new(Guid.NewGuid().ToString(),day,"",DateTimeOffset.Now);
        Go(3);
        editor!.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
    }
    void Journal()
    {
        var notes=diary.On(day);
        activeNote??=notes.FirstOrDefault()??new(Guid.NewGuid().ToString(),day,"",DateTimeOffset.Now);
        saved=Text("输入后自动保存",13,"527775");
        editor=new TextBox{Text=activeNote.Body,AcceptsReturn=true,TextWrapping=Microsoft.UI.Xaml.TextWrapping.Wrap,
            PlaceholderText="写下这一天的想法…",Height=256,FontSize=16,Padding=new(14),CornerRadius=new(9)};
        editor.TextChanged+=(_,_)=>{
            dirty=true;
            saveDue=DateTimeOffset.Now.AddMilliseconds(650);
            saved.Text="正在编辑…";
        };
        ContentArea.Children.Add(Card(Stack(14,Pair(Text(day.ToString("M 月 d 日"),19,"213F40",true),
            Btn("＋  新建一篇",()=>SelectNote(null))),editor,Pair(saved,Btn("保存并刷新",()=>Go(3),true)))));
        var recap="【专注回顾】"+Recap(Summary.Read(db,day,day));
        ContentArea.Children.Add(Card(Stack(8,Text(recap),Btn("追加到当前日记",()=>{
            if(editor.Text.Contains(recap)){Alert("已插入相同回顾。");return;}
            editor.Text+=Environment.NewLine+recap; Flush();
        }))));
        foreach(var old in db.Read<Note>("noteHistory",day).Where(n=>n.Id==activeNote.Id).Take(10)){
            ContentArea.Children.Add(Card(Stack(6,Text("同步前的本地版本 · "+old.Edited.LocalDateTime),Text(old.Body),
                Btn("另存为新日记",()=>{var copy=old with{Id=Guid.NewGuid().ToString(),Edited=DateTimeOffset.Now};diary.Save(copy);SelectNote(copy);}))));
        }
        noteList=Stack(10);
        ContentArea.Children.Add(Card(noteList));
        RefreshNotes();
    }
    void RefreshNotes()
    {
        if(page!=3 || noteList==null)return;
        var list=noteList;
        list.Children.Clear();
        list.Children.Add(Text("这一天的日记",17,"213F40",true));
        var notes=diary.On(day);
        foreach(var n in notes)
        {
            var b=Btn("",()=>SelectNote(n));
            var label=Text(n.Edited.ToString("HH:mm")+"     "+(n.Body.Length==0?"（空白）":n.Body.ReplaceLineEndings(" ")));
            label.MaxLines=1;
            label.TextTrimming=Microsoft.UI.Xaml.TextTrimming.CharacterEllipsis;
            b.Content=label;
            b.HorizontalAlignment=Microsoft.UI.Xaml.HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment=Microsoft.UI.Xaml.HorizontalAlignment.Left;
            list.Children.Add(b);
        }
        
    }
}



