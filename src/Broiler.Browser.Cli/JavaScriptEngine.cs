using System.Reflection;

namespace Broiler.Cli;

/// <summary>
/// The JavaScript engine this build runs its pages on, for what a report says of it: Broiler.VM under
/// <c>Debug-VM</c>/<c>Release-VM</c> and Broiler.JS otherwise. <c>BrowserApp.NewScriptEngine</c> makes it, and the build
/// has nothing of the other one.
/// </summary>
internal static class JavaScriptEngine
{
#if BROILER_VM_JS
    /// <summary>Its name as a reader knows it.</summary>
    public const string Name = "Broiler.VM";

    /// <summary>
    /// What a report has to add to the number of exceptions it has seen of the engine. What the engine or the DOM throws is one
    /// of .NET on Broiler.VM as well. What a page throws is not, unless nothing in the page catches it, or it passes through a
    /// function of the engine's on the way, such as <c>forEach</c>.
    /// </summary>
    public const string ExceptionsSeen = "caught ones included, but for most of those that the page itself threw and caught";

    /// <summary>The assembly that runs the page's JavaScript, which has the engine's version.</summary>
    public static Assembly Assembly => typeof(Broiler.VM.Profile.JavaScript.JavaScriptProfile).Assembly;

    /// <summary>
    /// Whether an exception of the type with the full name <paramref name="type"/> is one of the page's JavaScript. One that
    /// leaves the script is thrown twice more, as another type each time, on its way to the browser.
    /// </summary>
    public static bool IsThrownInJavaScript(string type) => type == "Broiler.VM.Profile.JavaScript.JsThrow";

    /// <summary>
    /// Whether an exception of the type with the full name <paramref name="type"/> is one that the engine throws on the
    /// page's behalf, and not one of the code around it. Its regular expressions are in an assembly of their own.
    /// </summary>
    public static bool Throws(string type) =>
        type.StartsWith("Broiler.VM.", StringComparison.Ordinal) || type.StartsWith("Broiler.JSeal.", StringComparison.Ordinal) ||
        type.StartsWith("Broiler.Regex.", StringComparison.Ordinal);
#else
    /// <summary>Its name as a reader knows it.</summary>
    public const string Name = "Broiler.JS";

    /// <summary>
    /// What a report has to add to the number of exceptions it has seen of the engine. Every one of JavaScript is one of .NET
    /// on Broiler.JS.
    /// </summary>
    public const string ExceptionsSeen = "caught ones included";

    /// <summary>The assembly that runs the page's JavaScript, which has the engine's version.</summary>
    public static Assembly Assembly => typeof(Broiler.JavaScript.Engine.JSContext).Assembly;

    /// <summary>
    /// Whether an exception of the type with the full name <paramref name="type"/> is one that the engine throws on the
    /// page's behalf, and not one of the code around it.
    /// </summary>
    public static bool Throws(string type) => type.StartsWith("Broiler.JavaScript", StringComparison.Ordinal);

    /// <summary>Whether an exception of the type with the full name <paramref name="type"/> is one of the page's JavaScript.</summary>
    public static bool IsThrownInJavaScript(string type) => Throws(type);
#endif
}
