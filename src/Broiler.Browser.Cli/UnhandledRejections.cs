using Broiler.HtmlBridge.Logging;
#if !BROILER_VM_JS
using Broiler.JavaScript.BuiltIns.Promise;
#endif

namespace Broiler.Cli;

/// <summary>
/// Promises rejected with nothing to handle them — a browser's <c>Uncaught (in promise)</c> — which a
/// diagnostics bundle reports and nothing else in a capture would ever hear about: a rejection
/// travels through the promise machinery rather than out of an evaluation, so no catch block in the
/// pipeline sees it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Broiler.JS says which they are, and Broiler.VM does not.</b> The tracker is the engine's own. JSEAL has no
/// contract for it, and the VM's JavaScript profile no hook, so a build on Broiler.VM cannot tell
/// (<see cref="AreKnown"/>), and its reports say that instead of a number.
/// </para>
/// <para>
/// The Broiler repository compiled this in only when a patch adding the tracker had been applied to
/// its Broiler.JS checkout. The tracker ships in the Broiler.JS packages now, so every build on that engine has it.
/// </para>
/// </remarks>
internal static class UnhandledRejections
{
#if BROILER_VM_JS
    /// <summary>Whether the engine of this build says which rejections nobody has handled.</summary>
    public static bool AreKnown => false;

    /// <summary>Does nothing: the engine collects none.</summary>
    public static void Track(bool enabled)
    {
    }

    /// <summary>Does nothing: the engine collects none.</summary>
    public static void Report()
    {
    }
#else
    /// <summary>Whether the engine of this build says which rejections nobody has handled.</summary>
    public static bool AreKnown => true;

    /// <summary>Turns the engine's collection of unhandled rejections on or off.</summary>
    public static void Track(bool enabled) => JSPromiseRejectionTracker.Enabled = enabled;

    /// <summary>
    /// Logs every rejection collected since the last report. Empty unless a diagnostics bundle turned
    /// collection on, so an ordinary capture pays a lock and an empty list.
    /// </summary>
    public static void Report()
    {
        foreach (var rejection in JSPromiseRejectionTracker.TakePending())
        {
            RenderLogger.Log(
                LogCategory.JavaScript,
                LogLevel.Error,
                "CaptureService.UnhandledRejection",
                $"Unhandled promise rejection: {rejection.Describe()}");
        }
    }
#endif
}
