using Broiler.HtmlBridge;

namespace Broiler.Browser;

/// <summary>
/// What the document of a page's session depends on. As long as it is the same, so is the document, and nobody has to make it and
/// compare: that costs more than most steps of a page.
/// </summary>
/// <param name="RenderVersion">Moves with whatever the page's scripts, or the user, change in it.</param>
/// <param name="ScrollX">How far the page is scrolled. It has the places of boxes that an anchor moves with it.</param>
/// <param name="ScrollY">The same, down the page.</param>
internal readonly record struct DocumentState(long RenderVersion, double ScrollX, double ScrollY)
{
    /// <summary>The state of <paramref name="session"/> now, or one like any other for a page without a session.</summary>
    public static DocumentState Of(InteractiveSession? session) =>
        session is null ? default : new(session.RenderVersion, session.ViewportScroll.X, session.ViewportScroll.Y);
}
