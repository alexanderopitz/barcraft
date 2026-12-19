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

        // emergency switch: "Barcraft.exe --restore" (or /restore) shows the Windows taskbar again
        bool restore = args.Any(IsRestoreArgument);
        if (restore) Barcraft.Core.TaskbarHider.EmergencyRestore();

        AppInstance key = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (!key.IsCurrent)
        {
            // a running Barcraft opens its settings, or with --restore stops replacing the taskbar
            AppActivationArguments activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            // redirect on a worker thread: waiting on the STA thread can deadlock
            Task.Run(() => key.RedirectActivationToAsync(activation).AsTask()).Wait();
            return 0;
        }
        if (restore) return 0; // nothing was running: the taskbar is back, done

        key.Activated += (_, e) =>
        {
            string arguments = (e.Data as Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs)?.Arguments ?? "";
            bool wantsRestore = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(IsRestoreArgument);
            App.Instance?.RunOnUi(app =>
            {
                if (wantsRestore) app.Store.Update(s => s.TaskbarMode = Barcraft.Core.TaskbarMode.Supplement);
                else app.ShowSettings();
            });
        };

        Application.Start(init =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App(args);
        });
        return 0;
    }

    static bool IsRestoreArgument(string a) =>
        a.Equals("--restore", StringComparison.OrdinalIgnoreCase) || a.Equals("/restore", StringComparison.OrdinalIgnoreCase);
}
