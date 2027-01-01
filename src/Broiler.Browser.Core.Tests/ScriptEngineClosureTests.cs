using Broiler.HtmlBridge;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// A build of the browser has one JavaScript engine: Broiler.VM under <c>Debug-VM</c>/<c>Release-VM</c>, Broiler.JS otherwise. A
/// <c>-VM</c> build that had Broiler.JS as well would run, and would not start any more once Native AOT has compiled it.
/// </summary>
public sealed class ScriptEngineClosureTests
{
#if BROILER_VM_JS
    private const string Own = "Broiler.VM.", Other = "Broiler.JavaScript.";
#else
    private const string Own = "Broiler.JavaScript.", Other = "Broiler.VM.";
#endif

    [Fact]
    public void TheBuildHasNothingOfTheOtherEngine()
    {
        // What the application's deps.json lists: a file that an earlier build left beside it does not count.
        var assemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(Path.GetFileName).ToArray();

        Assert.Contains(assemblies, static name => name!.StartsWith(Own, StringComparison.Ordinal));
        Assert.DoesNotContain(assemblies, static name => name!.StartsWith(Other, StringComparison.Ordinal));
    }

    [Fact]
    public void AndTheBrowserRunsItsPagesOnIt()
    {
        using var session = BrowserApp.NewScriptEngine(new DomBridgeFactory()).ExecuteInteractive(
            ["document.body.id = 'ran';"], [], "<body></body>", "https://example.test/");

        Assert.Contains("id=\"ran\"", session!.CurrentHtml());
        Assert.Contains(AppDomain.CurrentDomain.GetAssemblies(), static loaded => loaded.GetName().Name!.StartsWith(Own, StringComparison.Ordinal));
    }
}
