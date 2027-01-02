using Broiler.Graphics.Imaging;
using Broiler.HtmlBridge;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// Pages that draw with WebGL look in the window as they do in Chromium, within a tolerance. <c>WebGLScenes/README.md</c> has that, and
/// says where the pictures come from.
/// </summary>
public class WebGLSceneTests
{
    private const int Width = 400;
    private const int Height = 300;

    /// <summary>A difference that nobody sees, of 255.</summary>
    private const int SmallDifference = 8;

    [WebGLFact]
    public void A_Triangle() => LooksLikeInChromium("triangle", onePixelIn: 1000);

    [WebGLFact]
    public void A_Cube_With_A_Texture() => LooksLikeInChromium("cube", onePixelIn: 1000);

    [WebGLLibraryFact]
    public void A_Scene_Of_Babylon() => LooksLikeInChromium("babylon", onePixelIn: 200, "babylon.js");

    [WebGLLibraryFact]
    public void A_Scene_Of_Pixi() => LooksLikeInChromium("pixi", onePixelIn: 200, "pixi.min.js");

    private static void LooksLikeInChromium(string name, int onePixelIn, string? library = null)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("broiler-webgl-");
        try
        {
            string scenes = Path.Combine(AppContext.BaseDirectory, "WebGLScenes");
            string page = Path.Combine(folder.FullName, name + ".html");
            File.Copy(Path.Combine(scenes, name + ".html"), page);
            if (library is not null)
                File.Copy(Path.Combine(WebGLLibraryFactAttribute.Folder!, library), Path.Combine(folder.FullName, library));

            using WebGLCanvasContexts contexts = WebGLSetting.TurnOn();
            using var window = new TestWindow(new Uri(page).AbsoluteUri, canvasContexts: contexts);

            // The page says in its address that it is ready. An engine of JavaScript can take long to compile the library.
            DateTimeOffset deadline = DateTimeOffset.UtcNow.AddMinutes(library is null ? 1 : 8);
            while (!window.Address.Contains('#') && DateTimeOffset.UtcNow < deadline)
            {
                if (!window.Tick())
                    Thread.Sleep(5);
            }

            Assert.EndsWith("#done", window.Address);
            window.Tick();
            using BBitmap picture = window.Picture();
            using BBitmap expected = BBitmap.Decode(Path.Combine(scenes, "chromium", name + ".png"));
            Assert.Equal((Width, Height), (expected.Width, expected.Height));

            (int left, int top) = ((int)window.PageArea.Left, (int)window.PageArea.Top);
            int largest = 0;
            var different = new List<(int X, int Y)>();
            for (int y = 0; y < Height; y++)
            {
                // The window has a line of its own along its edge.
                for (int x = 1; x < Width; x++)
                {
                    var (one, other) = (expected.GetPixel(x, y), picture.GetPixel(left + x, top + y));
                    int difference = Math.Max(Math.Abs(one.R - other.R), Math.Max(Math.Abs(one.G - other.G), Math.Abs(one.B - other.B)));
                    largest = Math.Max(largest, difference);
                    if (difference > SmallDifference)
                        different.Add((x, y));
                }
            }

            Assert.True(
                different.Count <= Width * Height / onePixelIn,
                $"{different.Count} pixels differ by more than {SmallDifference}, the worst by {largest}. The first ones: {string.Join(' ', different.Take(10))}");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

/// <summary>A test that needs a library for WebGL as well, in the folder that <c>BROILER_WEBGL_LIBRARIES</c> names.</summary>
public sealed class WebGLLibraryFactAttribute : FactAttribute
{
    public static string? Folder { get; } = Environment.GetEnvironmentVariable("BROILER_WEBGL_LIBRARIES") is { Length: > 0 } folder ? folder : null;

    public WebGLLibraryFactAttribute()
    {
        Timeout = 600000;
        Skip = Folder is null ? "BROILER_WEBGL_LIBRARIES names no folder with Babylon.js and PixiJS (WebGLScenes/README.md)." : new WebGLFactAttribute().Skip;
    }
}
