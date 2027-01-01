using System.Text.Json;
using Broiler.Cli.Analysis;
using Broiler.HtmlBridge;

namespace Broiler.Cli.Tests;

/// <summary>
/// <c>--analyze</c> end to end, on pages written for each test: what it writes, what it finds, and
/// that it runs a page on the engine the window has.
/// </summary>
[Collection(CaptureCollection.Name)]
public sealed class PageAnalysisTests : IDisposable
{
    /// <summary>A page with one of each kind of problem the analysis looks for.</summary>
    private const string ProblemPage = """
        <html>
        <head>
        <title>Problem page</title>
        <link rel="stylesheet" href="site.css">
        <style>
          body { font-family: 'Definitely Missing Font', serif; }
          #wide { width: 3000px; height: 10px; }
          .broken { colr: red; }
          my-button:defined { outline: 1px dotted; }
          .glass { backdrop-filter: blur(4px); }
        </style>
        </head>
        <body>
        <p id="twice">one</p><p id="twice">two</p>
        <div id="wide"></div></span>
        <div class="glass"><button>Go</button></div>
        <img src="data:image/png;base64,bm90IGFuIGltYWdl" alt="not an image">
        <p id="out"></p>
        <script src="app.js"></script>
        <script>
          console.log('console-marker');
          try { throw new Error('caught-js-marker'); } catch (e) { }
          document.getElementById('out').textContent = 'measured ' + document.getElementById('wide').getBoundingClientRect().width;
          missingPlatformFeatureMarker();
        </script>
        </body>
        </html>
        """;

    private readonly TestPages _pages = new();

    public void Dispose() => _pages.Dispose();

    private async Task<(int ExitCode, string Directory, JsonElement Report, string Console)> AnalyzeAsync(
        string url,
        TimeSpan? watchdog = null,
        Action<int>? exit = null,
        string? directory = null,
        bool window = true,
        int width = 800,
        int height = 600)
    {
        directory ??= _pages.Output("analysis-" + Guid.NewGuid().ToString("N")[..8]);
        var console = new StringWriter();
        var exitCode = await new PageAnalyzer(
            new PageAnalysisOptions
            {
                Url = url,
                OutputDirectory = directory,
                Width = width,
                Height = height,
                Watchdog = watchdog,
                RenderInWindow = window,
            },
            console,
            exit).RunAsync();

        using var report = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "report.json")));
        return (exitCode, directory, report.RootElement.Clone(), console.ToString());
    }

    private string WriteProblemPage()
    {
        _pages.Write("site.css", "h1 { color: #123; }\n.x { color: ; }\n");
        _pages.Write("app.js", "window.fromExternalScript = 'external-script-marker';");
        return _pages.Write("page.html", ProblemPage);
    }

    [Fact(Timeout = 600000)]
    public async Task CanvasPixelsReachTheScreenshotWithoutBecomingScriptVisibleAttributes()
    {
        var url = _pages.Write("canvas.html", """
            <!doctype html><body style="margin:0"><canvas id="c" width="40" height="40"></canvas><div id="out"></div>
            <script>var c=document.getElementById('c'),x=c.getContext('2d');x.fillStyle='red';x.fillRect(0,0,40,40);
            document.getElementById('out').textContent=c.hasAttribute('data-broiler-canvas-bitmap');</script>
            """);
        var (exitCode, directory, report, _) = await AnalyzeAsync(url, window: false, width: 80, height: 80);
        Assert.Equal(PageAnalyzer.Completed, exitCode);
        Assert.Equal(0, report.GetProperty("scripting").GetProperty("failures").GetInt32());
        var html = await File.ReadAllTextAsync(Path.Combine(directory, "document-after-scripts.html"));
        Assert.Contains(">false</div>", html);
        using var image = Broiler.Graphics.Imaging.BBitmap.Decode(Path.Combine(directory, "screenshot.png"));
        var pixel = image.GetPixel(20, 20);
        Assert.Equal(255, pixel.R);
        Assert.Equal(0, pixel.G);
        Assert.Equal(0, pixel.B);
    }

    [Fact(Timeout = 600000)]
    public async Task An_Analysis_Writes_Its_Report_Screenshots_Logs_And_The_Pages_Files()
    {
        var (exitCode, directory, _, _) = await AnalyzeAsync(WriteProblemPage());

        Assert.Equal(PageAnalyzer.Completed, exitCode);
        foreach (var file in (string[])["report.html", "report.md", "report.json", "screenshot.png", "screenshot-without-scripts.png",
                     "screenshot-boxes.png", "exceptions.log", "exceptions.json", "javascript-errors.log", "console.log",
                     "messages.log", "network.json", "network.har", "document-as-fetched.html", "document-after-scripts.html",
                     "document-as-rendered.html", "layout/fragment-tree.txt", "resources/index.json"])
        {
            Assert.True(File.Exists(Path.Combine(directory, file)), $"{file} was not written");
        }

        Assert.True(File.Exists(Path.Combine(directory, "bridge-phases.json")));
        using var checkpoint = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "checkpoint-before-window.json")));
        Assert.False(checkpoint.RootElement.GetProperty("report").GetProperty("completed").GetBoolean());
        Assert.Equal(JsonValueKind.Array, checkpoint.RootElement.GetProperty("bridgePhases").ValueKind);
        Assert.Equal(JsonValueKind.Array, checkpoint.RootElement.GetProperty("network").ValueKind);
        Assert.False(File.Exists(Path.Combine(directory, "analysis-in-progress.txt")));

        // The page's own files: the external script and stylesheet as fetched, the inline script as run.
        var archived = string.Concat(Directory.GetFiles(Path.Combine(directory, "resources")).Select(File.ReadAllText));
        Assert.Contains("external-script-marker", archived, StringComparison.Ordinal);
        Assert.Contains("h1 { color: #123; }", archived, StringComparison.Ordinal);
        Assert.Contains("console-marker", archived, StringComparison.Ordinal);
    }

    /// <summary>
    /// What a page throws and catches itself is how it quietly takes a fallback path. Broiler.VM keeps most of that to itself, and
    /// the report says so.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task An_Exception_The_Page_Caught_Itself_Is_In_The_Exception_Log()
    {
        var (_, directory, report, _) = await AnalyzeAsync(WriteProblemPage());

        var log = await File.ReadAllTextAsync(Path.Combine(directory, "exceptions.log"));
        var markdown = await File.ReadAllTextAsync(Path.Combine(directory, "report.md"));
#if BROILER_VM_JS
        Assert.DoesNotContain("caught-js-marker", log, StringComparison.Ordinal);
        Assert.Contains("(caught ones included, but for most of those that the page itself threw and caught)", markdown, StringComparison.Ordinal);
#else
        Assert.Contains("caught-js-marker", log, StringComparison.Ordinal);
        Assert.Contains("(caught ones included)", markdown, StringComparison.Ordinal);
#endif
        Assert.Contains("first-chance [scripts]", log, StringComparison.Ordinal);
        Assert.True(report.GetProperty("scripting").GetProperty("javaScriptExceptions").GetInt64() >= 1);
    }

    /// <summary>
    /// Every error of the engine or of the DOM counts once, whether the page caught it or not, and however often it is thrown
    /// again on its way out of the script.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task Each_Exception_In_JavaScript_Is_Counted_Once()
    {
        var url = _pages.Write("errors.html", """
            <!DOCTYPE html><html><body><script>
              try { null.x; } catch (e) { }
              try { JSON.parse('{'); } catch (e) { }
              try { document.querySelector('##'); } catch (e) { }
              try { [1].forEach(() => { throw new Error('through a function of the engine'); }); } catch (e) { }
              undeclared;
            </script></body></html>
            """);

        var (_, _, report, _) = await AnalyzeAsync(url, window: false);

        Assert.Equal(1, report.GetProperty("scripting").GetProperty("failures").GetInt32());
        Assert.Equal(5, report.GetProperty("scripting").GetProperty("javaScriptExceptions").GetInt64());
    }

#if BROILER_VM_JS
    /// <summary>Broiler.VM ends a script that does not come to an end. This takes it some seconds.</summary>
    [Fact(Timeout = 600000)]
    public async Task A_Page_Whose_Scripts_The_Engine_Stopped_Is_Reported_As_That()
    {
        var url = _pages.Write("endless.html", """
            <!DOCTYPE html><html><body><p id="out">before</p>
            <script>document.getElementById('out').textContent = 'started';</script>
            <script>for (;;) { }</script>
            <script>document.getElementById('out').textContent = 'never';</script>
            </body></html>
            """);

        var (exitCode, directory, report, _) = await AnalyzeAsync(url, window: false);

        Assert.Equal(PageAnalyzer.Completed, exitCode);
        Assert.True(report.GetProperty("scripting").GetProperty("scriptsStopped").GetBoolean());
        Assert.Contains(
            report.GetProperty("findings").EnumerateArray(),
            static f => f.GetProperty("severity").GetString() == "error" && f.GetProperty("title").GetString() == "The engine stopped the page's scripts");
        Assert.DoesNotContain("its load event fired", await File.ReadAllTextAsync(Path.Combine(directory, "report.md")), StringComparison.Ordinal);
        Assert.Equal("started", CaptureServiceTests.TextOf(await File.ReadAllTextAsync(Path.Combine(directory, "document-after-scripts.html")), "out"));
    }
#endif

    [Fact(Timeout = 600000)]
    public async Task The_Findings_Name_The_Problems_The_Page_Was_Written_With()
    {
        var (_, _, report, _) = await AnalyzeAsync(WriteProblemPage());

        var titles = report.GetProperty("findings").EnumerateArray()
            .Select(static f => f.GetProperty("title").GetString() + " | " + f.GetProperty("detail").GetString())
            .ToArray();

        Assert.Contains(titles, static t => t.Contains("quirks mode", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("missingPlatformFeatureMarker", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("used more than once", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("div#wide", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("CSS parse problem", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("colr", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("Definitely Missing Font", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("end tag(s) that match no open element", StringComparison.Ordinal) && t.Contains("</span>", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("guesses at", StringComparison.Ordinal) && t.Contains(":defined", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("layout does not apply", StringComparison.Ordinal) && t.Contains("backdrop-filter", StringComparison.Ordinal));
        Assert.Contains(titles, static t => t.Contains("renderer reported", StringComparison.Ordinal) && t.Contains("Failed extract image from inline data", StringComparison.Ordinal));
    }

    /// <summary>
    /// An svg's content is drawn by the SVG renderer, not laid out in boxes: an icon's title and
    /// description, which are never drawn, and an svg's text, which is, are not text laid out with no
    /// size. A div laid out with no height still is.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task An_Svgs_Content_Is_Not_Text_Laid_Out_With_No_Size()
    {
        var (_, _, report, _) = await AnalyzeAsync(_pages.Write("svg.html", """
            <!DOCTYPE html>
            <html><head><title>Icons</title></head><body>
            <p>Save <svg width="16" height="16"><title>Save icon</title><desc>A disk</desc><rect width="16" height="16"/></svg></p>
            <p>Chart <svg width="120" height="30"><text x="0" y="20">Drawn text</text></svg></p>
            <div style="height: 0; overflow: hidden">collapsed-marker</div>
            </body></html>
            """));

        var collapsed = report.GetProperty("layout").GetProperty("collapsedWithText").EnumerateArray()
            .Select(static c => c.GetProperty("element").GetString() + ": " + c.GetProperty("detail").GetString())
            .ToArray();

        var only = Assert.Single(collapsed);
        Assert.Contains("collapsed-marker", only, StringComparison.Ordinal);
    }

    [Fact(Timeout = 600000)]
    public async Task Embedded_Source_Text_Is_Not_Reported_As_A_Collapsed_Label()
    {
        var (exitCode, _, report, _) = await AnalyzeAsync(_pages.Write("embedded-source.html", """
            <!DOCTYPE html>
            <html><head><title>Embedded source</title></head><body>
            <div>
              <style>.source-marker { color: red; }</style>
              <script type="application/json">{"source-marker": true}</script>
              <p>Visible content</p>
            </div>
            <div style="height: 0; overflow: hidden">collapsed-label-marker</div>
            </body></html>
            """), window: false);

        Assert.Equal(PageAnalyzer.Completed, exitCode);
        var collapsed = report.GetProperty("layout").GetProperty("collapsedWithText").EnumerateArray()
            .Select(static finding => finding.GetProperty("detail").GetString())
            .ToArray();

        Assert.Contains("collapsed-label-marker", Assert.Single(collapsed), StringComparison.Ordinal);
    }

    /// <summary>
    /// The layout knows nothing of a timeline, and that matters only to a page that names one. <c>animation: fade 1s</c> sets
    /// <c>animation-timeline</c> to its initial value, and the same goes for the start and the end of its range.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task An_Initial_Value_Is_Not_Reported_As_Ignored()
    {
        var (_, _, report, _) = await AnalyzeAsync(_pages.Write("animation.html", """
            <!DOCTYPE html>
            <html><head><title>Animation</title><style>
            @keyframes fade { from { opacity: 0 } }
            p { animation: fade 1s }
            div { animation-timeline: scroll() }
            </style></head><body><p>Fades in</p><div>Follows the scroll position</div></body></html>
            """), window: false);

        var ignored = report.GetProperty("css").GetProperty("notAppliedByLayout").EnumerateArray()
            .Select(static u => u.GetProperty("property").GetString() + ": " + u.GetProperty("value").GetString());

        Assert.Equal(["animation-timeline: scroll()"], ignored);
    }

    /// <summary>
    /// The page is shown in the browser window as well, and a plain page looks the same there as in
    /// the analysis's own render: the window image is written and no finding compares the two.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task The_Page_Is_Shown_In_The_Browser_Window_Too()
    {
        var (_, directory, report, _) = await AnalyzeAsync(_pages.Write(
            "plain.html", "<!DOCTYPE html><html><body><h1>Plain</h1><p>A paragraph of ordinary text.</p></body></html>"));

        Assert.True(File.Exists(Path.Combine(directory, WindowProbe.ImageName)));
        var window = report.GetProperty("window");
        Assert.True(window.GetProperty("settled").GetBoolean());
        var difference = window.GetProperty("differenceRatio").GetDouble();
        Assert.True(difference < Triage.WindowDifferenceThreshold, $"{difference:P1} of the page area differs.");
        Assert.DoesNotContain(
            report.GetProperty("findings").EnumerateArray(),
            static f => f.GetProperty("title").GetString()!.Contains("browser window", StringComparison.Ordinal));
    }

    [Fact(Timeout = 600000)]
    public async Task No_Window_Leaves_The_Window_Out()
    {
        var (_, directory, report, _) = await AnalyzeAsync(
            _pages.Write("plain.html", "<!DOCTYPE html><html><body><p>text</p></body></html>"), window: false);

        Assert.False(File.Exists(Path.Combine(directory, WindowProbe.ImageName)));
        Assert.Equal(JsonValueKind.Null, report.GetProperty("window").ValueKind);
        var phase = Assert.Single(report.GetProperty("phases").EnumerateArray(), static p => p.GetProperty("name").GetString() == "window");
        Assert.Contains("--no-window", phase.GetRawText(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The window scrolls to a URL's fragment and the analysis's render shows the top of the page, so
    /// the window's image is written and not compared, and the report says why.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task A_Url_With_A_Fragment_Is_Shown_In_The_Window_But_Not_Compared()
    {
        var (_, directory, report, _) = await AnalyzeAsync(_pages.Write(
            "long.html",
            "<!DOCTYPE html><html><body><div style=\"height: 3000px\">top</div><p id=\"target\">target</p></body></html>") + "#target");

        Assert.True(File.Exists(Path.Combine(directory, WindowProbe.ImageName)));
        var window = report.GetProperty("window");
        Assert.Equal(JsonValueKind.Null, window.GetProperty("differenceRatio").ValueKind);
        Assert.Contains("#target", window.GetProperty("notCompared").GetString(), StringComparison.Ordinal);
        var phase = Assert.Single(report.GetProperty("phases").EnumerateArray(), static p => p.GetProperty("name").GetString() == "window");
        Assert.Contains("not compared", phase.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A script's geometry question is answered from a real layout, and the recorder that times those
    /// layouts hands back the same answer the bridge would have had without it.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task Geometry_Questions_Are_Timed_Without_Changing_Their_Answers()
    {
        var (_, directory, report, _) = await AnalyzeAsync(WriteProblemPage());

        var html = await File.ReadAllTextAsync(Path.Combine(directory, "document-after-scripts.html"));
        Assert.Equal("measured 3000", CaptureServiceTests.TextOf(html, "out"));
        Assert.True(report.GetProperty("scripting").GetProperty("geometryRequests").GetInt32() >= 1);
    }

    [Fact(Timeout = 600000)]
    public async Task The_Analysis_Names_Its_Engine()
    {
        var (_, _, report, _) = await AnalyzeAsync(WriteProblemPage());

        var environment = report.GetProperty("environment");
        Assert.Equal(EngineTestServiceTests.Engine, environment.GetProperty("engine").GetString());
        Assert.Matches(@"^\d+\.\d+\.\d+", environment.GetProperty("engineVersion").GetString());
        Assert.Equal(EngineTestServiceTests.Engine, report.GetProperty("scripting").GetProperty("engine").GetString());
    }

    /// <summary>
    /// A rejection that nobody handles is a failure of the page's. Broiler.VM does not say which those are, and the report
    /// does not make that a zero.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task Unhandled_Rejections_Are_Counted_Or_Said_To_Be_Unknown()
    {
        var page = _pages.Write("rejecting.html", "<html><body><script>Promise.reject(new Error('rejected-marker'));</script></body></html>");
        var (_, directory, report, _) = await AnalyzeAsync(page);

        var rejections = report.GetProperty("scripting").GetProperty("unhandledRejections");
        var markdown = await File.ReadAllTextAsync(Path.Combine(directory, "report.md"));
#if BROILER_VM_JS
        Assert.Equal(JsonValueKind.Null, rejections.ValueKind);
        Assert.Contains("not known: Broiler.VM does not report them", markdown);
#else
        Assert.Equal(1, rejections.GetInt32());
        Assert.Contains("rejected-marker", markdown);
#endif
    }

    [Fact(Timeout = 600000)]
    public async Task A_Document_That_Cannot_Be_Loaded_Fails_The_Run_And_Still_Reports()
    {
        var missing = new Uri(Path.Combine(_pages.Root, "does-not-exist.html")).AbsoluteUri;

        var (exitCode, _, report, _) = await AnalyzeAsync(missing);

        Assert.Equal(PageAnalyzer.Failed, exitCode);
        var load = report.GetProperty("phases").EnumerateArray().First(static p => p.GetProperty("name").GetString() == "load");
        Assert.Equal("failed", load.GetProperty("outcome").GetString());
    }

    /// <summary>
    /// A directory reused for a new analysis loses what the earlier one wrote — its watchdog.md, the
    /// resources its index listed — and keeps what someone else put there.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task A_Reused_Directory_Loses_The_Earlier_Analysis_And_Keeps_Everything_Else()
    {
        var directory = _pages.Output("reused-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(directory, "resources"));
        File.WriteAllText(Path.Combine(directory, "report.json"), "{}");
        File.WriteAllText(Path.Combine(directory, "watchdog.md"), "# stale");
        File.WriteAllText(Path.Combine(directory, "notes.txt"), "mine");
        File.WriteAllText(Path.Combine(directory, "resources", "0042-stale-script.js"), "stale");
        File.WriteAllText(Path.Combine(directory, "resources", "mine.txt"), "mine");
        File.WriteAllText(Path.Combine(directory, "resources", "index.json"), "[{\"SavedAs\":\"0042-stale-script.js\"}]");

        var (exitCode, _, _, _) = await AnalyzeAsync(_pages.Write("plain.html", "<!DOCTYPE html><p>plain</p>"), directory: directory);

        Assert.Equal(PageAnalyzer.Completed, exitCode);
        Assert.False(File.Exists(Path.Combine(directory, "watchdog.md")));
        Assert.False(File.Exists(Path.Combine(directory, "resources", "0042-stale-script.js")));
        Assert.True(File.Exists(Path.Combine(directory, "notes.txt")));
        Assert.True(File.Exists(Path.Combine(directory, "resources", "mine.txt")));
    }

    /// <summary>
    /// A page that keeps the analysis busy past its limit still leaves its evidence: the watchdog writes
    /// what it knows and ends the process — here, a test's stand-in for the exit.
    /// </summary>
    [Fact(Timeout = 600000)]
    public async Task The_Watchdog_Writes_What_It_Knows_And_Ends_The_Run()
    {
        var url = _pages.Write("busy.html", """
            <!DOCTYPE html><html><body><p>busy</p>
            <script>var until = Date.now() + 4000; while (Date.now() < until) { }</script>
            </body></html>
            """);
        var exitCodes = new List<int>();

        var (exitCode, directory, report, console) = await AnalyzeAsync(url, TimeSpan.FromMilliseconds(1500), code =>
        {
            lock (exitCodes)
                exitCodes.Add(code);
        });

        Assert.Equal([PageAnalyzer.WatchdogExit], exitCodes);
        Assert.Contains("WATCHDOG", console, StringComparison.Ordinal);

        // The run went on once the busy script ended, found the reports claimed and wrote nothing:
        // the report on disk is the watchdog's, not a completed one written over it.
        Assert.Equal(PageAnalyzer.WatchdogExit, exitCode);
        Assert.False(report.GetProperty("completed").GetBoolean());
        Assert.StartsWith("stopped by the watchdog", report.GetProperty("watchdogFired").GetString(), StringComparison.Ordinal);

        // Which phase it stops in depends on how fast the machine loads the page; that it names one does not.
        var watchdog = await File.ReadAllTextAsync(Path.Combine(directory, "watchdog.md"));
        Assert.Contains("stopped by the watchdog", watchdog, StringComparison.Ordinal);
        Assert.Matches("in the [a-z-]+ phase", watchdog);
    }

    [Theory(Timeout = 600000)]
    [InlineData(1280, 900)]
    [InlineData(800, 600)]
    public async Task Analysis_Initial_Scripts_And_Layout_See_Configured_Viewport(int width, int height)
    {
        var page = """
            <!DOCTYPE html>
            <html>
            <head>
            <style>
              #box { width: 50vw; height: 50px; }
            </style>
            </head>
            <body>
            <div id="box"></div>
            <p id="viewport-out"></p>
            <p id="screen-out"></p>
            <p id="media-out"></p>
            <p id="layout-out"></p>
            <script>
              document.getElementById('viewport-out').textContent = window.innerWidth + 'x' + window.innerHeight;
              document.getElementById('screen-out').textContent = screen.width + 'x' + screen.height;
              document.getElementById('media-out').textContent = window.matchMedia('(min-width: 1000px)').matches ? 'wide' : 'narrow';
              document.getElementById('layout-out').textContent = 'box-' + document.getElementById('box').getBoundingClientRect().width;
            </script>
            </body>
            </html>
            """;

        var url = _pages.Write($"viewport-analysis-{width}x{height}.html", page);
        var (exitCode, dir, report, _) = await AnalyzeAsync(url, window: false, width: width, height: height);

        Assert.Equal(PageAnalyzer.Completed, exitCode);
        Assert.Equal($"{width}×{height}", report.GetProperty("viewport").GetString());

        var afterHtml = await File.ReadAllTextAsync(Path.Combine(dir, "document-after-scripts.html"));
        Assert.Contains($"id=\"viewport-out\">{width}x{height}<", afterHtml, StringComparison.Ordinal);
        Assert.Contains($"id=\"screen-out\">{width}x{height}<", afterHtml, StringComparison.Ordinal);
        var expectedMedia = width >= 1000 ? "wide" : "narrow";
        Assert.Contains($"id=\"media-out\">{expectedMedia}<", afterHtml, StringComparison.Ordinal);
        Assert.Contains($"id=\"layout-out\">box-{width / 2}<", afterHtml, StringComparison.Ordinal);
    }
}
