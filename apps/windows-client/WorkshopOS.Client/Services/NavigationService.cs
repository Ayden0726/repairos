using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace WorkshopOS.Client.Services;

public interface INavigationService
{
    bool NavigateRoot(Type pageType, object? parameter = null);
    bool CanNavigate { get; }
}

/// <summary>UI-thread root frame navigation with duplicate suppression.</summary>
public sealed class NavigationService : INavigationService
{
    private readonly object _gate = new();
    private Type? _lastType;
    private object? _lastParam;
    private DateTimeOffset _lastAt = DateTimeOffset.MinValue;

    public bool CanNavigate => App.MainWindowInstance is MainWindow { AppRootFrame: not null };

    public bool NavigateRoot(Type pageType, object? parameter = null)
    {
        if (pageType is null) return false;
        lock (_gate)
        {
            if (_lastType == pageType
                && Equals(_lastParam, parameter)
                && (DateTimeOffset.UtcNow - _lastAt) < TimeSpan.FromMilliseconds(400))
            {
                return true;
            }
        }

        bool Go()
        {
            if (App.MainWindowInstance is not MainWindow window) return false;
            var frame = window.AppRootFrame;
            if (frame is null) return false;
            try
            {
                var ok = parameter is null ? frame.Navigate(pageType) : frame.Navigate(pageType, parameter);
                if (ok)
                {
                    lock (_gate)
                    {
                        _lastType = pageType;
                        _lastParam = parameter;
                        _lastAt = DateTimeOffset.UtcNow;
                    }
                    AppStartup.CurrentPage = pageType.Name;
                }
                return ok;
            }
            catch (Exception ex)
            {
                CrashLog.Write(ex, $"NavigationService.NavigateRoot({pageType.Name})");
                return false;
            }
        }

        var queue = DispatcherQueue.GetForCurrentThread();
        if (queue is null || queue.HasThreadAccess) return Go();

        var done = false;
        var result = false;
        using var wait = new ManualResetEventSlim(false);
        queue.TryEnqueue(() =>
        {
            try { result = Go(); }
            finally
            {
                done = true;
                wait.Set();
            }
        });
        wait.Wait(TimeSpan.FromSeconds(5));
        return done && result;
    }
}
