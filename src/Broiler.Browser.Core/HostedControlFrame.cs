using Broiler.Graphics.Geometry;
using Broiler.UI;

namespace Broiler.Browser;

/// <summary>
/// Holds a control that the window draws over an element of the page, as far as the page shows that: what a box cuts off
/// of it (<see cref="OverflowClip"/>) is not drawn and takes no press.
/// </summary>
internal sealed class HostedControlFrame : UiElement
{
    private readonly UiElement _control;
    private BRect _place;

    // What the page shows around the control, in the window, when that cuts something off of it. Otherwise it is not
    // clipped, for the ring around one with the focus is drawn outside of it.
    private BRect? _clip;

    public HostedControlFrame(UiElement control)
    {
        _control = control ?? throw new ArgumentNullException(nameof(control));
        IsTabStop = false;
        Hide();
        AddChild(control);
    }

    /// <summary>
    /// Whether anything shows of a control at <paramref name="place"/> in the window, of which the page shows
    /// <paramref name="clip"/>, or all when that is null.
    /// </summary>
    public static bool IsInView(BRect place, BRect? clip) => clip is not { } shown || !place.Intersect(shown).IsEmpty;

    /// <summary>Shows the control at <paramref name="place"/>, as far as that is in <paramref name="clip"/>.</summary>
    public void Show(BRect place, BRect? clip)
    {
        BRect shown = clip is { } around ? place.Intersect(around) : place;
        _place = place;
        _clip = shown == place ? null : clip;
        Visibility = UiVisibility.Visible;
        _control.Visibility = UiVisibility.Visible;
        Measure(place.Size);
        Arrange(shown);

        // The frame is where it was when the control has moved behind the edge that cuts it off.
        _control.Arrange(place);
    }

    public void Hide()
    {
        Visibility = UiVisibility.Collapsed;
        _control.Visibility = UiVisibility.Collapsed;
    }

    protected override BSize MeasureCore(BSize availableSize) => _control.Measure(availableSize);

    protected override void ArrangeCore(BRect finalRect) => _control.Arrange(_place);

    protected override BRect? GetClipBoundsForChild(UiElement child) => _clip;

    protected override void RenderCore(UiRenderContext context)
    {
        if (_clip is not { } clip)
        {
            base.RenderCore(context);
            return;
        }

        context.RenderList.PushClip(clip);
        base.RenderCore(context);
        context.RenderList.PopClip();
    }
}
