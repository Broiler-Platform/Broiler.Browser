using Broiler.Graphics.WebGL;
using Broiler.HtmlBridge;

namespace Broiler.Browser;

/// <summary>
/// The setting for WebGL: off, unless the user turns it on. Then <c>getContext('webgl')</c> and <c>getContext('webgl2')</c> answer
/// <see langword="null"/>, as in any browser that cannot do it.
/// </summary>
/// <remarks>
/// <para>
/// Khronos, which owns the name, asks that a browser does not offer WebGL by default before it passes every test of the conformance
/// suite, and that whatever turns it on earlier says so. Broiler does not pass them all yet.
/// </para>
/// <para>
/// There is a reason of our own, too. The scripts and shaders of a page are checked here, but what is left of them runs in the
/// graphics driver, in this process. A fault of the driver then ends the browser, or worse, and nothing stops a page that draws for
/// too long. So whoever turns WebGL on has to know that (<see cref="Notice"/>).
/// </para>
/// </remarks>
internal static class WebGLSetting
{
    /// <summary>What turns it on, on the command line of every program that shows or captures pages.</summary>
    public const string Switch = "--webgl";

    /// <summary>What the user is told then.</summary>
    public const string Notice =
        "WebGL is on. This implementation does not conform to the WebGL specification yet, so a page can look wrong. " +
        "The programs that pages write for the graphics card run in your graphics driver: a page can make the browser slow or " +
        "end it, and a fault of the driver can do more. Use it with pages that you trust.";

    /// <summary>
    /// Opens the graphics driver for pages, for as long as the result is not disposed of. Without a driver pages get no context, and
    /// <see cref="WebGLCanvasContexts.Diagnostic"/> says why.
    /// </summary>
    /// <remarks>
    /// A page does not learn the name of the graphics card: it tells users apart.
    /// </remarks>
    public static WebGLCanvasContexts TurnOn() =>
        new(new WebGLDeviceOptions { ShaderTrust = WebGLShaderTrust.UntrustedAtOwnRisk, RevealsGraphicsCard = false });

    /// <summary>What to print when <paramref name="contexts"/> is there: the notice, and whether there is a driver at all.</summary>
    public static string Describe(WebGLCanvasContexts contexts) =>
        contexts.HasDriver ? Notice : $"{Notice}{Environment.NewLine}But pages get no context: {contexts.Diagnostic}";
}
