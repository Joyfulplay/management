using Microsoft.Win32;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Windowing;

namespace TimeFlow;

public sealed partial class MainWindow
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Preferences = @"Software\TimeFlow 1.5";
    static string StartupCommand => $"\"{Environment.ProcessPath}\" --tray";
    readonly TrayIcon tray;
    bool stayInTray = true;
    nint Handle => WinRT.Interop.WindowNative.GetWindowHandle(this);

    public void Start(bool background)
    {
        if (!background || !tray.Available) Activate();
        if (!tray.Available) Alert("托盘图标不可用，关闭窗口将退出程序。");
    }

    public void RestoreWindow()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        Activate();
        TrayIcon.SetForegroundWindow(Handle);
    }

    void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!Flush()) { args.Cancel = true; return; }
        if (stayInTray && tray.Ensure())
        {
            args.Cancel = true;
            sender.Hide();
        }
    }

    void Quit()
    {
        if (!Flush()) { RestoreWindow(); return; }
        AppWindow.Closing -= OnClosing;
        Close();
    }

    void TrayCommand(int choice)
    {
        switch (choice)
        {
            case 1: RestoreWindow(); break;
            case 2 when !demo:
                try { ToggleTracking(); }
                catch (Microsoft.Data.Sqlite.SqliteException)
                {
                    RestoreWindow();
                    Alert("无法更改记录状态，请检查磁盘空间。");
                }
                break;
            case 3: RestoreWindow(); Go(4); break;
            case 4: Quit(); break;
        }
    }

    static bool AccessError(Exception e) => e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException;

    void DesktopSettings()
    {
        LanPanel();
        ExchangePanel();
        bool startup = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            startup = string.Equals(key?.GetValue("TimeFlow 1.5") as string, StartupCommand, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (AccessError(e)) { Alert("无法读取开机启动设置。"); }

        var login = SwitchRow("开机启动", "登录 Windows 后自动运行，仅显示托盘图标。", startup, enabled => {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) run.SetValue("TimeFlow 1.5", StartupCommand);
            else run.DeleteValue("TimeFlow 1.5", false);
        });
        var close = SwitchRow("关闭窗口时驻留托盘", "关闭后继续记录和计时。单击托盘图标可恢复窗口，右键可退出。", stayInTray, enabled => {
            using var key = Registry.CurrentUser.CreateSubKey(Preferences);
            key.SetValue("StayInTray", enabled ? 1 : 0);
            stayInTray = enabled;
        });
        ContentArea.Children.Add(Card(Stack(16,
            Pair(Text("启动与关闭",18,"183D39",true),Btn("退出 TimeFlow",Quit)),
            login, close)));
    }

    Grid SwitchRow(string title, string hint, bool value, Action<bool> save)
    {
        var toggle = new ToggleSwitch { IsOn=value, OnContent="开", OffContent="关", IsEnabled=!demo };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle,title);
        bool reverting = false;
        toggle.Toggled += (_,_) => {
            if (reverting) return;
            try { save(toggle.IsOn); }
            catch (Exception e) when (AccessError(e)) {
                reverting = true;
                toggle.IsOn = !toggle.IsOn;
                reverting = false;
                Alert($"无法保存“{title}”，请检查当前账户权限。");
            }
        };
        return Pair(Stack(4,Text(title,15,"193536",true),Text(hint,13,"577071")),toggle);
    }
}


