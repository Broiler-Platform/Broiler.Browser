using Broiler.Graphics.Color;
using Broiler.HtmlBridge;
using Broiler.JSeal;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// What scripts draw on canvases gets on screen without another document: an animation is not serialized, parsed and laid out for
/// each of its frames.
/// </summary>
/// <remarks>
/// It was. The bridge put a PNG of every canvas into the document, and a page of 1280 by 720 pixels took more than half a second for
/// each frame.
/// </remarks>
public class WindowCanvasTests
{
    /// <summary>A page whose canvas has another colour in every frame: its number as red.</summary>
    private static string Animated(string rest = "", string script = "", string style = "margin: 0") => $$"""
        <!DOCTYPE html><html><body style="{{style}}"><canvas id="c" width="40" height="30" style="display: block"></canvas><p id="out">text</p>{{rest}}
        <script>
        var ctx = document.getElementById('c').getContext('2d'), frame = 0;
        function draw() {
            frame++;
            ctx.fillStyle = 'rgb(' + frame + ', 0, 200)';
            ctx.fillRect(0, 0, 400, 300);
            {{script}}
            requestAnimationFrame(draw);
        }
        requestAnimationFrame(draw);
        </script></body></html>
        """;

    /// <summary>The colour of the page at a place, in the last frame of the window.</summary>
    private static (int R, int G, int B) At(TestWindow window, int x, int y)
    {
        using var picture = window.Picture();
        BColor color = picture.GetPixel((int)window.PageArea.Left + x, (int)window.PageArea.Top + y);
        return (color.R, color.G, color.B);
    }

    /// <summary>The page's text in the last frame. A word with a hyphen is drawn in two runs.</summary>
    private static string TextOf(TestWindow window) =>
        string.Concat(window.Texts().Where(text => window.PageArea.Contains(text.At)).Select(static text => text.Text));

    /// <summary>The tick runs the page's frame, and the window paints what it has: the same list, with the new picture.</summary>
    [Fact(Timeout = 600000)]
    public void An_Animation_On_A_Canvas_Is_Only_Painted()
    {
        using var file = new PageFile(Animated());
        using var window = new TestWindow(file.Url);
        window.Settle();

        int first = At(window, 5, 5).R;
        PageWork work = window.Work;
        var seen = new List<(int, int, int)>();
        for (int i = 0; i < 20; i++)
        {
            Assert.True(window.Tick());
            seen.Add(At(window, 5, 5));
        }

        Assert.Equal(Enumerable.Range(first + 1, 20).Select(static red => (red, 0, 200)), seen);
        Assert.Equal(work, window.Work);
    }

    /// <summary>
    /// A page that animates is done when it has loaded, and its user can go on. It was loading for a thousand frames before, and after
    /// that the status line said for ever that it was being rendered.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void A_Page_That_Animates_Is_Done()
    {
        using var file = new PageFile(Animated());
        using var window = new TestWindow(file.Url);
        window.Settle();

        Assert.InRange(At(window, 5, 5).R, 1, 30);
        Assert.True(window.Tick());
        Assert.True(window.PageHasWork);
        Assert.Equal("Done", window.Status);
    }

    /// <summary>A frame in which the page changes, too, shows that, and the next ones are only painted again.</summary>
    [Fact(Timeout = 600000)]
    public void A_Frame_That_Changes_The_Page_Shows_That()
    {
        using var file = new PageFile(Animated(script: "if (frame % 10 == 0) document.getElementById('out').textContent = 'frame-' + frame;"));
        using var window = new TestWindow(file.Url);
        window.Settle();

        PageWork before = window.Work;
        for (int i = 0; i < 30; i++)
            Assert.True(window.Tick());

        Assert.Equal($"frame-{At(window, 5, 5).R / 10 * 10}", TextOf(window));
        Assert.Equal((3, 3, 3), (window.Work.Documents - before.Documents, window.Work.Parses - before.Parses, window.Work.Layouts - before.Layouts));
    }

    /// <summary>A scroll moves the canvas with the page. That needs another list, and the layout that is there.</summary>
    [Fact(Timeout = 600000)]
    public void A_Canvas_Scrolls_With_The_Page()
    {
        using var file = new PageFile(Animated(rest: "<div style=\"height: 3000px\"></div>"));
        using var window = new TestWindow(file.Url);
        window.Settle();
        PageWork before = window.Work;

        Assert.Equal((255, 255, 255), At(window, 5, 40));
        window.Wheel(window.PageArea.Left + 200, window.PageArea.Top + 200, -0.25);
        for (int i = 0; i < 5; i++)
            Assert.True(window.Tick());

        Assert.Equal((255, 255, 255), At(window, 5, 20));
        int red = At(window, 5, 5).R;
        Assert.True(window.Tick());
        Assert.Equal((red + 1, 0, 200), At(window, 5, 5));
        Assert.Equal((before.Parses, before.Layouts), (window.Work.Parses, window.Work.Layouts));
        Assert.True(window.Work.RenderLists > before.RenderLists);
    }

    /// <summary>A canvas in a frame is painted from its surface like one of the page.</summary>
    [Fact(Timeout = 600000)]
    public void A_Canvas_In_A_Frame_Is_Only_Painted_Too()
    {
        string inner = Animated().Replace("&", "&amp;").Replace("\"", "&quot;");
        using var file = new PageFile($"<!DOCTYPE html><html><body style=\"margin: 0\"><iframe style=\"border: 0; display: block; width: 200px; height: 100px\" srcdoc=\"{inner}\"></iframe></body></html>");
        using var window = new TestWindow(file.Url);
        window.Settle();

        int first = At(window, 5, 5).R;
        PageWork work = window.Work;
        for (int i = 1; i <= 5; i++)
        {
            Assert.True(window.Tick());
            Assert.Equal((first + i, 0, 200), At(window, 5, 5));
        }

        Assert.InRange(first, 1, 30);
        Assert.Equal(work, window.Work);
    }

    /// <summary>A canvas that gets another size has another box, and shows its new picture there.</summary>
    [Fact(Timeout = 600000)]
    public void A_Canvas_Can_Grow()
    {
        using var file = new PageFile(Animated(script: "if (frame % 20 == 0) ctx.canvas.width += 50, ctx.fillStyle = '#00f', ctx.fillRect(0, 0, 400, 300);"));
        using var window = new TestWindow(file.Url);
        window.Settle();

        int width = At(window, 45, 5) == (255, 255, 255) ? 40 : 90;
        while (At(window, 5, 5) != (0, 0, 255))
            Assert.True(window.Tick());

        Assert.Equal((0, 0, 255), At(window, width + 45, 5));
        Assert.Equal((255, 255, 255), At(window, width + 55, 5));
        Assert.True(window.Tick());
        Assert.Equal(200, At(window, width + 45, 5).B);
    }

    /// <summary>
    /// A page that draws while it loads is painted while it loads. The window gets its document once, and after that only the word
    /// that there is something new to see.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void A_Canvas_Is_Painted_While_The_Page_Loads()
    {
        using var file = new PageFile("""
            <!DOCTYPE html><html><body style="margin: 0"><canvas id="c" width="40" height="30" style="display: block"></canvas>
            <script>
            var ctx = document.getElementById('c').getContext('2d'), n = 0;
            (function next() {
                if (++n > 20) return;
                ctx.fillStyle = 'rgb(' + n + ', 0, 200)';
                ctx.fillRect(0, 0, 40, 30);
                var until = Date.now() + 40;
                while (Date.now() < until) { }
                setTimeout(next, 20);
            })();
            </script></body></html>
            """);
        using var window = new TestWindow(file.Url);

        var seen = new List<int>();
        var deadline = DateTimeOffset.UtcNow.AddMinutes(2);
        while (window.Status != "Done" && DateTimeOffset.UtcNow < deadline)
        {
            if (window.Tick() && At(window, 5, 5) is { B: 200 } color)
                seen.Add(color.R);
            Thread.Sleep(5);
        }

        window.Settle();
        Assert.Equal((20, 0, 200), At(window, 5, 5));
        Assert.True(seen.Distinct().Count() > 2, $"seen while the page loaded: {string.Join(' ', seen)}");
        Assert.Equal(seen.Order(), seen);
    }

    /// <summary>Without the setting, there is no WebGL: no context, and nothing that a page could take for one.</summary>
    [Fact(Timeout = 600000)]
    public void WebGL_Is_Off()
    {
        using var file = new PageFile("""
            <!DOCTYPE html><html><body><canvas id="c"></canvas><p id="out">not-run</p>
            <script>
            var c = document.getElementById('c');
            document.getElementById('out').textContent = ['webgl', 'experimental-webgl', 'webgl2'].map(function (type) { return String(c.getContext(type)); })
                .concat(typeof WebGLRenderingContext, typeof WebGL2RenderingContext).join('-');
            </script></body></html>
            """);
        using var window = new TestWindow(file.Url);
        window.Settle();

        Assert.Equal("null-null-null-undefined-undefined", TextOf(window));
    }

    /// <summary>
    /// With the setting, pages draw with WebGL. The page is loaded on a worker and animated on the window's thread, and its frames
    /// take the same way to the screen. It does not learn whose graphics card that is.
    /// </summary>
    [WebGLFact]
    public void With_The_Setting_Pages_Draw_With_WebGL()
    {
        using WebGLCanvasContexts contexts = WebGLSetting.TurnOn();
        Assert.True(contexts.HasDriver, contexts.Diagnostic);
        using var file = new PageFile("""
            <!DOCTYPE html><html><body style="margin: 0"><canvas id="c" width="40" height="30" style="display: block"></canvas><p id="out">not-run</p>
            <script>
            var gl = document.getElementById('c').getContext('webgl2', { antialias: false }), frame = 0;
            requestAnimationFrame(function draw() {
                gl.clearColor(++frame / 255, 0, 200 / 255, 1);
                gl.clear(gl.COLOR_BUFFER_BIT);
                requestAnimationFrame(draw);
            });
            document.getElementById('out').textContent = [gl.getParameter(gl.VENDOR), gl.getParameter(gl.RENDERER), gl.getExtension('WEBGL_debug_renderer_info')].join('/').replace(/ /g, '-');
            </script></body></html>
            """);
        using var window = new TestWindow(file.Url, canvasContexts: contexts);
        window.Settle();

        int first = At(window, 5, 5).R;
        PageWork work = window.Work;
        for (int i = 1; i <= 20; i++)
        {
            Assert.True(window.Tick());
            Assert.Equal((first + i, 0, 200), At(window, 5, 5));
        }

        Assert.InRange(first, 1, 30);
        Assert.Equal(work, window.Work);
        Assert.Equal("Broiler/Broiler-WebGL/", TextOf(window));
    }

    /// <summary>A graphics card that can be used again brings its page to life, though nobody has touched the window.</summary>
    [Fact(Timeout = 600000)]
    public void What_Comes_From_Outside_Wakes_The_Page()
    {
        var contexts = new Outside();
        using var file = new PageFile("<!DOCTYPE html><html><body><canvas></canvas><script>document.querySelector('canvas').getContext('webgl');</script></body></html>");
        using var window = new TestWindow(file.Url, canvasContexts: contexts);
        window.Settle();
        Assert.False(window.PageHasWork);

        bool ran = false;
        contexts.Page!.QueueTask(() => ran = true, TimeSpan.FromMilliseconds(30));
        var deadline = DateTimeOffset.UtcNow.AddMinutes(1);
        while (!ran && DateTimeOffset.UtcNow < deadline)
        {
            window.Tick();
            Thread.Sleep(5);
        }

        Assert.True(ran);
    }

    /// <summary>Gives no contexts, and keeps the way back to the page.</summary>
    private sealed class Outside : ICanvasContextProvider, ICanvasContextSession
    {
        public ICanvasContextHost? Page { get; private set; }

        public ICanvasContextSession Begin(ICanvasContextHost page)
        {
            Page = page;
            return this;
        }

        public ICanvasContext? GetContext(JsValue canvas, string type, JsValue options) => null;

        public void BeginTask()
        {
        }

        public void EndTask()
        {
        }

        public void EndFrame()
        {
        }

        public void Dispose()
        {
        }
    }

    /// <summary>A page in a file of its own, which goes when the test is over.</summary>
    private sealed class PageFile : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"broiler-canvas-{Guid.NewGuid():N}.html");

        public PageFile(string html) => File.WriteAllText(_path, html);

        public string Url => new Uri(_path).AbsoluteUri;

        public void Dispose() => File.Delete(_path);
    }
}
