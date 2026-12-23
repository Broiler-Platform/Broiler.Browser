using System.Drawing;
using Broiler.Layout.IR;

namespace Broiler.Browser;

/// <summary>
/// What the boxes of a page show of an element in them. The renderer cuts a box's content off at its padding edge; a
/// control that the window draws over the element itself has to end there too.
/// </summary>
/// <remarks>
/// A checkbox in a box that scrolls was drawn over whatever is below the box while it was still out of view there, and
/// could be pressed. Since the wheel scrolls such a box, the checkboxes of a list would have come out at its top as well.
/// </remarks>
internal static class OverflowClip
{
    /// <summary>What boxes do to what is in them.</summary>
    /// <param name="Shown">The part of the page, in its layout coordinates, that they show; null when they cut nothing off.</param>
    /// <param name="Moved">How far the wheel has moved what is in them since the page was laid out.</param>
    public readonly record struct Effect(RectangleF? Shown, PointF Moved);

    /// <summary>
    /// What the boxes around the element at <paramref name="place"/> do to it. An element that the layout does not have
    /// is neither cut off nor moved.
    /// </summary>
    /// <param name="page">The page as it was laid out last.</param>
    /// <param name="place">Where the element is in that: its border box.</param>
    /// <param name="shift">What the wheel has moved since, if anything.</param>
    public static Effect Around(Fragment? page, RectangleF place, WheelShift? shift = null)
    {
        if (page is null)
            return default;

        return Find(page, default, default, default, out Effect effect) ? effect : default;

        // What is absolute is cut off by the positioned box that it is placed in and those around that, and what is
        // fixed by none, unless a transform holds it.
        bool Find(Fragment box, Effect around, Effect aroundAbsolute, Effect aroundFixed, out Effect found)
        {
            string position = box.Style.Position;
            Effect outside = box.TopLayerOrder is not null ? default
                : position == "absolute" ? aroundAbsolute
                : position == "fixed" ? aroundFixed
                : around;
            if (box.Children.Count == 0 && IsAt(box.Bounds, place))
            {
                found = outside;
                return true;
            }

            Effect inside = outside;
            if (box.Style.Overflow is "hidden" or "clip" or "auto" or "scroll")
            {
                RectangleF shown = PaddingBox(box);
                bool isMoved = shift is { IsFrame: false } moved && moved.IsAt(shown);
                shown.Offset(outside.Moved);
                inside = new Effect(outside.Shown is { } outer ? RectangleF.Intersect(outer, shown) : shown, isMoved ? shift!.Value.By : outside.Moved);
            }

            bool isTransformed = box.Style.Transform is { Length: > 0 } transform && transform != "none";
            foreach (Fragment child in box.Children)
            {
                if (Find(child, inside, position != "static" || isTransformed ? inside : aroundAbsolute, isTransformed ? inside : aroundFixed, out found))
                    return true;
            }

            // A select has its options in it.
            found = outside;
            return box.Children.Count > 0 && IsAt(box.Bounds, place);
        }
    }

    private static bool IsAt(RectangleF box, RectangleF place) =>
        Math.Abs(box.X - place.X) < 0.1f && Math.Abs(box.Y - place.Y) < 0.1f &&
        Math.Abs(box.Width - place.Width) < 0.1f && Math.Abs(box.Height - place.Height) < 0.1f;

    private static RectangleF PaddingBox(Fragment box) => RectangleF.FromLTRB(
        box.Bounds.Left + (float)box.Border.Left,
        box.Bounds.Top + (float)box.Border.Top,
        box.Bounds.Right - (float)box.Border.Right,
        box.Bounds.Bottom - (float)box.Border.Bottom);
}
