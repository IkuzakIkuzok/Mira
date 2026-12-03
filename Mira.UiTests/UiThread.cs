extern alias MiraApp;

using System.Globalization;

namespace Mira.UiTests;

/// <summary>Runs each UI test on an isolated STA thread with a real Windows Forms message loop.</summary>
internal static class UiThread
{
    private static readonly Lazy<bool> Configuration = new(() =>
    {
        MiraApp::ApplicationConfiguration.Initialize();
        return true;
    });

    internal static Task RunAsync(Action test) => RunAsync(() =>
    {
        test();
        return Task.CompletedTask;
    });

    /// <summary>Propagates failures after the loop has exited and its dispatcher has been disposed.</summary>
    /// <remarks>
    /// Awaiting inside the callback retains the Windows Forms synchronization context. A separate
    /// application context keeps the loop alive when a test closes or replaces its forms.
    /// </remarks>
    internal static Task RunAsync(Func<Task> test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
                _ = Configuration.Value;
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: true);
                using var context = new ApplicationContext();
                using var dispatcher = new Control();
                dispatcher.CreateControl();
                dispatcher.BeginInvoke(async () =>
                {
                    try { await test(); }
                    catch (Exception exception) { failure = exception; }
                    finally { context.ExitThread(); }
                });
                Application.Run(context);
            }
            catch (Exception exception) { failure = exception; }
            if (failure is null) completion.SetResult();
            else completion.SetException(failure);
        })
        { IsBackground = true, Name = "Mira UI test" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
