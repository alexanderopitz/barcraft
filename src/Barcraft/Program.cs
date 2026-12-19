using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Barcraft;

/// <summary>
/// Entry point. Only one Barcraft runs at a time: starting it again (e.g. from the Start menu)
/// asks the running copy to open its settings.
/// </summary>
public static class Program
{
    const string InstanceKey = "Barcraft.Main";

    [STAThread]
    static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        AppInstance key = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (!key.IsCurrent)
        {
            AppActivationArguments activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            // redirect on a worker thread: waiting on the STA thread can deadlock
            Task.Run(() => key.RedirectActivationToAsync(activation).AsTask()).Wait();
            return 0;
        }

        key.Activated += (_, _) => App.Instance?.RunOnUi(app => app.ShowSettings());

        Application.Start(init =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App(args);
        });
        return 0;
    }
}
