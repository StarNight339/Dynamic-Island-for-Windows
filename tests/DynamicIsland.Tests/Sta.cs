using System.Runtime.ExceptionServices;

namespace DynamicIsland.Tests;

/// <summary>WPF controls must be created on an STA thread; xUnit runs tests on MTA thread-pool threads.</summary>
/// <remarks>
/// Test classes run in parallel, so bodies are run one at a time: WPF's font cache and Emoji.Wpf's text parsing are
/// not safe to drive from several STA threads at once (a rare flaky failure with long emoji titles).
/// </remarks>
internal static class Sta
{
    private static readonly object Gate = new();

    public static void Run(Action action)
    {
        lock (Gate) RunAlone(action);
    }

    private static void RunAlone(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Throw(error);
    }
}
