using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace TimeFlow;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : Application
{
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
    private MainWindow? _window;
    private readonly EventWaitHandle show = new(false, EventResetMode.AutoReset, @"Local\TimeFlow.Show.01a26b48.1.5");
    private readonly Mutex instance = new(false, @"Local\TimeFlow.Windows.01a26b48.1.5");
    
    /// <summary>
    /// Initializes the singleton application object.  This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        SetCurrentProcessExplicitAppUserModelID("TimeFlow.Desktop.1.5");
        InitializeComponent();
    }

    /// <summary>
    /// Invoked when the application is launched.
    /// </summary>
    /// <param name="args">Details about the launch request and process.</param>
    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        bool background = Environment.GetCommandLineArgs().Skip(1).Contains("--tray");
        try
        {
            if (!instance.WaitOne(0)) { if (!background) show.Set(); Exit(); return; }
        }
        catch (AbandonedMutexException) { /* Previous instance ended unexpectedly. */ }
        _window = new MainWindow();
        var queue = _window.DispatcherQueue;
        var listener = ThreadPool.RegisterWaitForSingleObject(show, (_,_) =>
            queue.TryEnqueue(_window.RestoreWindow), null, Timeout.Infinite, false);
        _window.Closed += (_,_) => listener.Unregister(null);
        if(Environment.GetCommandLineArgs().Contains("--check-ui")){
            queue.TryEnqueue(_window.CheckPages);
            return;
        }
        _window.Start(background);
    }
}



