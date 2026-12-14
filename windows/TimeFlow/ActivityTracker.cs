using System.Diagnostics;
using System.Runtime.InteropServices;
using TimeFlow.Core;

namespace TimeFlow;

// Keep sampling isolated from the view so a standalone collector can replace it.
sealed class ActivityTracker(History history)
{
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint Size, Tick; }
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint window,out uint pid);
    [DllImport("user32")] static extern bool GetLastInputInfo(ref Input info);
    Interval? active;
    public void Stop()=>active=null;
    public void Sample(DateTimeOffset now)
    {
        var input=new Input{Size=8};
        if(!GetLastInputInfo(ref input) || unchecked((uint)Environment.TickCount-input.Tick)>180000)
        { Stop(); return; }
        GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
        if(pid==0){ Stop(); return; }
        string title;
        try { using var p=Process.GetProcessById((int)pid); title=p.ProcessName; }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { Stop(); return; }
        if(active!=null && now>=active.End && now-active.End<TimeSpan.FromSeconds(20))
        {
            active=active with {End=now};
            history.Record(active);
            if(title==active.Title)return;
        }
        active=new(Guid.NewGuid().ToString(),title,now,now);
    }
}
