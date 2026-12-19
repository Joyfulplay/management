using System.Runtime.InteropServices;

namespace TimeFlow;

sealed class TrayIcon : IDisposable
{
    const uint Callback = 0x8001, Add = 0, Modify = 1, Delete = 2;
    readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    readonly SubclassProc proc;
    readonly Action<int> command;
    readonly Func<string?> trackingLabel;
    IconData data;
    public bool Available { get; private set; }

    public TrayIcon(nint hwnd, Action<int> command, Func<string?> trackingLabel)
    {
        this.command = command;
        this.trackingLabel = trackingLabel;
        proc = WindowProc;
        data = new() {
            size = (uint)Marshal.SizeOf<IconData>(), hwnd = hwnd, id = 1,
            flags = 7, callback = Callback, tip = "TimeFlow",
            icon = ExtractIcon(0, Environment.ProcessPath!, 0)
        };
        if (data.icon > 1 && SetWindowSubclass(hwnd, proc, 1, 0))
            Available = Shell_NotifyIcon(Add, ref data);
    }

    public bool Ensure()
    {
        if (data.icon <= 1 || !SetWindowSubclass(data.hwnd, proc, 1, 0)) return false;
        return Available = Shell_NotifyIcon(Modify, ref data) || Shell_NotifyIcon(Add, ref data);
    }

    nint WindowProc(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint extra)
    {
        if (msg == Callback && w == data.id)
        {
            switch ((int)l)
            {
                case 0x202: case 0x400: case 0x401: command(1); break;
                case 0x205: Menu(); break;
            }
            return 0;
        }
        if (msg == taskbarCreated && msg != 0 && !Ensure()) command(1);
        return DefSubclassProc(hwnd, msg, w, l);
    }

    void Menu()
    {
        var menu = CreatePopupMenu();
        if (menu == 0) return;
        try
        {
            AppendMenu(menu, 0, 1, "打开 TimeFlow");
            if (trackingLabel() is string label) AppendMenu(menu, 0, 2, label);
            AppendMenu(menu, 0, 3, "设置");
            AppendMenu(menu, 0x800, 0, null);
            AppendMenu(menu, 0, 4, "退出 TimeFlow");
            GetCursorPos(out var point);
            SetForegroundWindow(data.hwnd);
            int choice = TrackPopupMenu(menu, 0x102, point.X, point.Y, 0, data.hwnd, 0);
            PostMessage(data.hwnd, 0, 0, 0);
            if (choice != 0) command(choice);
        }
        finally { DestroyMenu(menu); }
    }

    public void UpdateTip(string text)
    {
        if(data.tip==text)return;
        data.tip=text;
        if(Available)Shell_NotifyIcon(Modify,ref data);
    }
    public void Notify(string message,bool sound)
    {
        var copy=data;
        copy.flags=16; copy.info=message; copy.title="TimeFlow";
        copy.infoFlags=sound?1u:17u;
        if(Available)Shell_NotifyIcon(Modify,ref copy);
    }
    public void Dispose()
    {
        RemoveWindowSubclass(data.hwnd, proc, 1);
        if (Available) Shell_NotifyIcon(Delete, ref data);
        if (data.icon > 1) DestroyIcon(data.icon);
        Available = false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct IconData
    {
        public uint size;
        public nint hwnd;
        public uint id, flags, callback;
        public nint icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip;
        public uint state, mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info;
        public uint version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string title;
        public uint infoFlags;
        public Guid guid;
        public nint balloon;
    }

    delegate nint SubclassProc(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint extra);
    [DllImport("comctl32")] static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint extra);
    [DllImport("comctl32")] static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);
    [DllImport("comctl32")] static extern nint DefSubclassProc(nint hwnd, uint msg, nuint w, nint l);
    [DllImport("shell32", CharSet=CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint action, ref IconData data);
    [DllImport("shell32", CharSet=CharSet.Unicode)] static extern nint ExtractIcon(nint instance,string path,uint index);
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] static extern nint CreatePopupMenu();
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern bool AppendMenu(nint menu,uint flags,nuint id,string? label);
    [DllImport("user32")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32")] static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32")] static extern int TrackPopupMenu(nint menu,uint flags,int x,int y,int reserved,nint owner,nint rect);
    [DllImport("user32")] static extern bool PostMessage(nint hwnd,uint msg,nuint w,nint l);
    [DllImport("user32")] internal static extern bool SetForegroundWindow(nint hwnd);
}

