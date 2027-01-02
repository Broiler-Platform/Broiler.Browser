using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Broiler.Browser.Core.Tests;
using Broiler.Graphics.Imaging;

namespace Broiler.Cli.Tests;

/// <summary>
/// The command line in a process of its own, as it was built. The other tests call into it from the test host's process, which
/// has the test host's runtime settings. A release build on Broiler.VM has those of the program that Native AOT makes of it
/// (<c>eng/Broiler.NativeAot.props</c>), and a package can go another way under them.
/// </summary>
/// <remarks>
/// <c>BROILER_CLI</c> in the environment names another program to run. CI asks a published one the same questions with it.
/// </remarks>
public sealed class CommandLineProcessTests : IDisposable
{
    /// <summary>A page that uses a little of everything which an engine, the bridge or the compiler could each leave out.</summary>
    private const string ScriptedPage = """
        <!DOCTYPE html>
        <html><head><title>Scripted page</title></head><body style="margin: 0; background: #0a0"><p id="box" style="width: 120px">box</p>
        <script type="module">
          import { twice } from './twice.js';
          done('module', twice(21));
          import('./twice.js').then(m => done('import', m.twice(4)));
        </script>
        <script>
          const results = {};
          function done(name, value) { results[name] = value; }
          class Counter extends EventTarget { #n = 0; up() { this.dispatchEvent(new CustomEvent('up', { detail: ++this.#n })); } }
          const counter = new Counter();
          counter.addEventListener('up', e => done('event', e.detail));
          counter.up();
          (async () => { await null; await new Promise(r => setTimeout(r, 20)); done('timer', true); })();
          done('format', new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2 }).format(1234.5));
          done('layout', document.getElementById('box').getBoundingClientRect().width);
          done('regex', 'a1b22'.replace(/(?<d>\d+)/gu, (m, d) => '[' + d + ']'));
          const drawing = document.createElement('canvas').getContext('2d');
          drawing.fillStyle = '#0a0';
          drawing.fillRect(0, 0, 9, 9);
          done('canvas', drawing.getImageData(4, 4, 1, 1).data.join());
        </script></body></html>
        """;

    private readonly TestPages _pages = new();

    public void Dispose() => _pages.Dispose();

    [Fact(Timeout = 600000)]
    public async Task Evaluates_What_The_Scripts_Of_A_Page_Did()
    {
        var output = _pages.Output("evaluated.json");

        var (exitCode, text) = await RunAsync(
            "--evaluate-page", Scripted(), "--output", output,
            "--evaluate", "JSON.stringify(results, Object.keys(results).sort())",
            "--evaluate", "missing()");

        Assert.True(exitCode == 0, text);
        var evaluations = Json(output).GetProperty("evaluations");
        Assert.Equal(
            """{"canvas":"0,170,0,255","event":1,"format":"1.234,50","import":8,"layout":120,"module":42,"regex":"a[1]b[22]","timer":true}""",
            evaluations[0].GetProperty("value").GetString());
        Assert.Contains("missing is not defined", evaluations[1].GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    /// <summary>A batch, so that the process also starts itself again for each of its inputs.</summary>
    [Fact(Timeout = 600000)]
    public async Task Captures_Pages_As_Their_Scripts_Left_Them()
    {
        var (exitCode, text) = await RunAsync(
            "--capture-image", Coloured("green", "#00ff00"),
            "--capture-image", Coloured("blue", "#0000ff"),
            "--output-dir", _pages.Output("images"),
            "--width", "64", "--height", "48");

        Assert.True(exitCode == 0, text);
        Assert.Equal((0, 255, 0), PixelOf("images/green.png"));
        Assert.Equal((0, 0, 255), PixelOf("images/blue.png"));
    }

    /// <summary>
    /// WebGL is off. Its switch turns it on, for every page of a batch, and says what that means. The program of Native AOT has to
    /// find the functions of the driver in its own way, which only a process of its own shows.
    /// </summary>
    [WebGLFact]
    public async Task The_Switch_Turns_WebGL_On()
    {
        var pages = new[] { "first", "second" }.Select(name => _pages.Write(name + ".html", """
            <!DOCTYPE html>
            <html><body style="margin: 0"><canvas width="64" height="48" style="display: block"></canvas><script>
              var gl = document.querySelector('canvas').getContext('webgl');
              if (gl) {
                gl.clearColor(1, 0.4, 0, 1);
                gl.clear(gl.COLOR_BUFFER_BIT);
              } else {
                document.documentElement.style.background = '#00f';
                document.querySelector('canvas').remove();
              }
            </script></body></html>
            """)).ToArray();
        string[] arguments =
            ["--capture-image", pages[0], "--capture-image", pages[1], "--output-dir", _pages.Output("webgl"), "--width", "64", "--height", "48"];

        var (exitCode, text) = await RunAsync(arguments);
        Assert.True(exitCode == 0, text);
        Assert.Equal((0, 0, 255), PixelOf("webgl/first.png"));

        (exitCode, text) = await RunAsync([.. arguments, "--webgl"]);
        Assert.True(exitCode == 0, text);
        Assert.Equal((255, 102, 0), PixelOf("webgl/first.png"));
        Assert.Equal((255, 102, 0), PixelOf("webgl/second.png"));

        (exitCode, text) = await RunAsync(
            "--evaluate-page", pages[0], "--evaluate", "gl.getError() + ' ' + gl.getParameter(gl.RENDERER)", "--output", _pages.Output("webgl.json"), "--webgl");
        Assert.True(exitCode == 0, text);
        Assert.Contains("does not conform", text, StringComparison.Ordinal);
        Assert.Equal("0 Broiler WebGL", Json("webgl.json").GetProperty("evaluations")[0].GetProperty("value").GetString());
    }

    [Fact(Timeout = 600000)]
    public async Task Analyzes_A_Page_And_Shows_It_In_The_Window()
    {
        var (exitCode, text) = await RunAsync(
            "--analyze", Scripted(), "--output-dir", _pages.Output("analysis"), "--width", "400", "--height", "300");

        Assert.True(exitCode == 0, text);
        Assert.Equal(JavaScriptEngine.Name, Json("analysis/report.json").GetProperty("environment").GetProperty("engine").GetString());
        foreach (var file in (string[])["network.json", "network.har", "exceptions.json", "diagnostics.json", "bridge-phases.json", "resources/index.json", "layout/fragments.json"])
            Assert.NotEqual(JsonValueKind.Null, Json("analysis/" + file).ValueKind);

        Assert.Equal((0, 170, 0), PixelOf("analysis/screenshot.png"));
        Assert.Equal((0, 170, 0), PixelOf("analysis/screenshot-window.png"));
    }

    private string Scripted()
    {
        _pages.Write("twice.js", "export const twice = n => 2 * n;");
        return _pages.Write("scripted.html", ScriptedPage);
    }

    private string Coloured(string name, string colour) => _pages.Write(name + ".html", $$"""
        <!DOCTYPE html>
        <html><body><script>document.documentElement.style.background = '{{colour}}';</script></body></html>
        """);

    private JsonElement Json(string name)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(_pages.Output(name)));
        return document.RootElement.Clone();
    }

    /// <summary>The colour of a pixel that none of the pages writes text on.</summary>
    private (int R, int G, int B) PixelOf(string name)
    {
        using var image = BBitmap.Decode(_pages.Output(name));
        var pixel = image.GetPixel(image.Width - 4, image.Height - 4);
        return (pixel.R, pixel.G, pixel.B);
    }

    private static async Task<(int ExitCode, string Text)> RunAsync(params string[] arguments)
    {
        var start = CommandLine();
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output + await error);
    }

    private static ProcessStartInfo CommandLine()
    {
        if (Environment.GetEnvironmentVariable("BROILER_CLI") is { Length: > 0 } named)
            return new ProcessStartInfo(named);

        // The dotnet that runs this test, which need not be the one on the path: <root>/shared/Microsoft.NETCore.App/<version>.
        var root = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory()).Parent!.Parent!.Parent!.FullName;
        var start = new ProcessStartInfo(Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
        start.ArgumentList.Add(typeof(Program).Assembly.Location);
        return start;
    }
}
