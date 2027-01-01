using Broiler.Graphics.Color;
using Broiler.Graphics.Imaging;
using static Broiler.Browser.Core.Tests.LoopbackHttpServer;

namespace Broiler.Browser.Core.Tests;

/// <summary>What the window makes of the styles of a page: an animation is drawn as it ends, and a keyword counts in any case.</summary>
/// <remarks>
/// The window draws a page again when something on it changes, and not for an animation. It drew one in its first frame, and none at all
/// that is written as <c>animation: fade 1s</c>. So what fades or moves into sight was never seen.
/// </remarks>
public class WindowPageStyleTests
{
    /// <summary>A blue box of 60 by 40 pixels at the top left is there, or it is not, as in Chromium 159 once its animations are over.</summary>
    [Theory(Timeout = 600000)]
    [InlineData(true, "#b { opacity: 0; animation: k 0.5s 0.3s forwards } @keyframes k { to { opacity: 1 } }")]
    [InlineData(true, "#b { animation-name: k; animation-duration: 1s } @keyframes k { from { transform: translateX(-400px) } }")]
    [InlineData(false, "#b { animation: k 1s forwards } @keyframes k { to { opacity: 0 } }")]
    [InlineData(true, "#b { opacity: 0 } #b.in { animation: k 0.5s forwards } @keyframes k { to { opacity: 1 } }",
        "setTimeout(function () { document.getElementById('b').className = 'in'; }, 10);")]
    [InlineData(true, "#b { background: none } #b::before { content: ''; display: block; height: 40px; background: #00f; opacity: 0; animation: k 1s forwards }" +
        " @keyframes k { to { opacity: 1 } }")]
    // An important declaration is stronger than an animation.
    [InlineData(true, "#b { transform: none !important; animation: k 1s forwards } @keyframes k { to { transform: translateX(400px) } }")]
    // A keyword counts in any case.
    [InlineData(false, "#b { display: NONE }")]
    [InlineData(false, "#b { position: ABSOLUTE; left: 200px }")]
    public void A_Box_Is_Seen_As_In_Chromium(bool isThere, string style, string script = "")
    {
        using var server = new LoopbackHttpServer();
        server.Map("/page", Reply.Text($$"""
            <!DOCTYPE html><html><head><style>body { margin: 0 } #b { width: 60px; height: 40px; background: #00f } {{style}}</style></head>
            <body><div id="b"></div><script>{{script}}</script></body></html>
            """));
        using var window = new TestWindow(server.Url("/page"));
        window.Settle();

        using BBitmap picture = window.Picture();
        Assert.Equal(isThere ? new BColor(0, 0, 255, 255) : BColor.White, picture.GetPixel((int)window.PageArea.Left + 30, (int)window.PageArea.Top + 20));
    }
}
