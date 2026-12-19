using System.Diagnostics;
using System.Runtime.InteropServices;
using TimeFlow.Core;

namespace TimeFlow;

// Keep sampling isolated from the view so a standalone collector can replace it.
sealed class ActivityTracker(History history,Catalog catalog)
{
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint Size, Tick; }
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint window,out uint pid);
    [DllImport("user32")] static extern bool GetLastInputInfo(ref Input info);
    readonly ActivitySampler sampler=new(history,catalog);
    readonly HashSet<string> probed=new(StringComparer.OrdinalIgnoreCase);
    public void Stop()=>sampler.Stop();
    public void Sample(DateTimeOffset now)
    {
        var input=new Input{Size=8};
        if(!GetLastInputInfo(ref input) || unchecked((uint)Environment.TickCount-input.Tick)>180000)
        { Stop(); return; }
        GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
        if(pid==0){ Stop(); return; }
        string title;
        using var process=OpenProcess(pid);
        if(process==null){ Stop(); return; }
        try { title=process.ProcessName; }
        catch(Exception e) when(ProbeError(e)){ Stop(); return; }
        sampler.Observe(title,now);
        var app=catalog.Get(title);
        if(app.Policy==Recording.Blocked || !probed.Add(title))return;
        try
        {
            var file=process.MainModule;
            if(file==null || file.FileName.StartsWith(@"\\"))return;
            var description=file.FileVersionInfo.FileDescription?.Trim();
            var name=app.Name==title && !string.IsNullOrWhiteSpace(description)?description:app.Name;
            if(file.FileName!=app.Executable || name!=app.Name)
                catalog.Edit([title],p=>p with {Executable=file.FileName,Name=name});
        }
        catch(Exception e) when(ProbeError(e)){ probed.Remove(title); }
    }
    static bool ProbeError(Exception e)=>e is ArgumentException or InvalidOperationException
        or System.ComponentModel.Win32Exception or UnauthorizedAccessException or IOException or NotSupportedException;
    static Process? OpenProcess(uint pid)
    {
        try { return Process.GetProcessById((int)pid); }
        catch(Exception e) when(ProbeError(e)){ return null; }
    }
}
