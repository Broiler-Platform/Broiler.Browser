using Broiler.HtmlBridge;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// A test that draws with the graphics driver. Without one it is skipped, and with <c>BROILER_REQUIRE_OPENGL=1</c> it runs and fails,
/// so that a machine that should have a driver cannot pass without it.
/// </summary>
public sealed class WebGLFactAttribute : FactAttribute
{
    private static readonly Lazy<string?> s_reason = new(static () =>
    {
        if (Environment.GetEnvironmentVariable("BROILER_REQUIRE_OPENGL") == "1")
            return null;

        using WebGLCanvasContexts contexts = WebGLSetting.TurnOn();
        return contexts.HasDriver ? null : $"There is no graphics driver here: {contexts.Diagnostic}";
    });

    public WebGLFactAttribute()
    {
        Timeout = 600000;
        Skip = s_reason.Value;
    }
}
