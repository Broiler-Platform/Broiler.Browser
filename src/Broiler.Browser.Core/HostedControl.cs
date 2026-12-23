using System.Drawing;
using Broiler.Graphics.Geometry;
using Broiler.Input;
using Broiler.Input.Mouse;
using Broiler.UI;

namespace Broiler.Browser;

/// <summary>
/// A control the window lays over an element of the page. It is drawn, and can be pressed, where the page shows the
/// element, and nowhere else.
/// </summary>
/// <remarks>
/// <para>
/// The control lies over the whole element, so what is left of it looks as it does when all of it is in view. This
/// element around it is only as large as that part: the session finds what is under the pointer by its bounds, so a
/// press beside the box that cuts the control off goes to what is drawn there.
/// </para>
/// <para>
/// The list a drop-down opens is not cut off with it. It is drawn after everything else and found where it is
/// (<see cref="UiElement.OverlayBounds"/>), as a browser opens it over the page.
/// </para>
/// </remarks>
internal sealed class HostedControl : UiElement
{
    /// <summary>What the boxes of the page around the element show, in the window; null when none cuts anything off.</summary>
    private BRect? _clip;

    public HostedControl(UiElement control)
    {
        Control = control ?? throw new ArgumentNullException(nameof(control));
        AddChild(control);
        Hide();
    }

    /// <summary>The control itself.</summary>
    public UiElement Control { get; }

    /// <summary>
    /// Lays the control over <paramref name="box"/>, the element's box on a page that the window shows in
    /// <paramref name="viewport"/>, scrolled down by <paramref name="scrollY"/>. An element with no box, or with none
    /// of it in view, has its control hidden.
    /// </summary>
    /// <returns>Whether any of the control can be seen.</returns>
    public bool Place(DrawnBox? box, BRect viewport, double zoom, double scrollY)
    {
        if (box is null || zoom <= 0)
        {
            Hide();
            return false;
        }

        BRect place = InWindow(box.Drawn);
        _clip = box.Clip is { } clip ? InWindow(clip) : null;
        BRect inView = place.Intersect(viewport);
        if (_clip is { } edge)
            inView = inView.Intersect(edge);

        if (inView.IsEmpty)
        {
            Hide();
            return false;
        }

        Visibility = UiVisibility.Visible;
        Control.Visibility = UiVisibility.Visible;
        Control.Measure(place.Size);
        Control.Arrange(place);
        Arrange(inView);
        return true;

        BRect InWindow(RectangleF rect) => new(
            viewport.Left + (rect.X * zoom),
            viewport.Top + (rect.Y * zoom) - scrollY,
            rect.Width * zoom,
            rect.Height * zoom);
    }

    /// <summary>Takes the control out of the window, where it is neither drawn nor pressed.</summary>
    public void Hide()
    {
        Control.Visibility = UiVisibility.Collapsed;
        Visibility = UiVisibility.Collapsed;
    }

    /// <summary>
    /// What the control that holds the pointer is to hear of <paramref name="input"/>. A press that is let go where the
    /// control is cut off was let go beside it, and does nothing (measured in Chromium). The control would take it for
    /// a click, since its bounds are those of the whole element.
    /// </summary>
    public static UiInputEvent ForPressedControl(UiInputEvent input, UiSession session)
    {
        if (input.MouseButtonTransition != MouseButtonTransition.Up ||
            session.CapturedElement is not { Parent: HostedControl hosted } pressed ||
            hosted.Bounds.Contains(input.Position) || !pressed.Bounds.Contains(input.Position))
        {
            return input;
        }

        return UiInputEvent.FromMouseButton(new MouseButtonEvent(
            input.Header,
            InputPoint.ClientDeviceIndependentPixels(double.MinValue, double.MinValue),
            MouseButtons.None,
            input.MouseButton,
            MouseButtonTransition.Up,
            input.Source));
    }

    /// <summary>The control is not laid out in these bounds, which are of what is seen of it: <see cref="Place"/> lays it out.</summary>
    protected override void ArrangeCore(BRect finalRect)
    {
    }

    protected override void RenderCore(UiRenderContext context)
    {
        if (_clip is { } clip)
            context.RenderList.PushClip(clip);

        base.RenderCore(context);

        if (_clip is not null)
            context.RenderList.PopClip();
    }

    protected override BRect? GetClipBoundsForChild(UiElement child) => _clip;
}
