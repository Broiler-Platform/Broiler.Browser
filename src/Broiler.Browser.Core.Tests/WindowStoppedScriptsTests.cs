#if BROILER_VM_JS
using static Broiler.Browser.Core.Tests.LoopbackHttpServer;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// Broiler.VM ends a script that does not come to an end, and all of the page's scripts with it. The window stays usable, shows the
/// page, and says what happened, as nothing on the page will answer any more.
/// </summary>
/// <remarks>Each of these takes the seconds that the engine gives an endless loop.</remarks>
public sealed class WindowStoppedScriptsTests : IDisposable
{
    private const string Stopped = "The page's scripts were stopped: one of them did not end";

    private readonly LoopbackHttpServer _server = new();

    public void Dispose() => _server.Dispose();

    [Fact(Timeout = 600000)]
    public void A_Script_That_Does_Not_End_Leaves_The_Page_And_A_Word_About_It()
    {
        using var window = Open("<p>pagemarker</p><script>for (;;) { }</script>");

        window.Settle(Stopped);

        Assert.True(window.IsInView("pagemarker"));
    }

    [Fact(Timeout = 600000)]
    public void So_Does_One_That_The_User_Started()
    {
        using var window = Open(
            "<p id=\"target\" style=\"position: absolute; left: 0; top: 0; width: 300px; height: 100px; margin: 0\">pagemarker</p>" +
            "<script>document.getElementById('target').addEventListener('click', () => { for (;;) { } });</script>");
        window.Settle();

        window.Click(window.PageArea.Left + 40, window.PageArea.Top + 30);

        window.Settle(Stopped);
        Assert.True(window.IsInView("pagemarker"));
    }

    private TestWindow Open(string body)
    {
        _server.Map("/page", Reply.Text($"<!DOCTYPE html><html><body>{body}</body></html>"));
        return new TestWindow(_server.Url("/page"));
    }
}
#endif
