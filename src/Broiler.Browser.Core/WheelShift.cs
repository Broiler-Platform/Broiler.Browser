using System.Drawing;
using Broiler.Layout.IR;

namespace Broiler.Browser;

/// <summary>
/// What the wheel moved in a box or a frame of the page since the page was laid out for the window: it is drawn moved, and
/// the page is laid out again when something else asks for that.
/// </summary>
/// <remarks>
/// To show a box where it is scrolled to otherwise takes parsing the page again and laying it out. That is some 0.6
/// seconds on a page of 3,000 elements and 4 on one of 10,000 (measured), where the view itself scrolls in 10
/// milliseconds: the wheel would have stopped the window at every notch.
/// </remarks>
/// <param name="Part">The part of the page that the box shows its content in, in layout coordinates.</param>
/// <param name="IsFrame">Whether it is the document of a frame.</param>
/// <param name="By">How far what is in it moved, in CSS pixels.</param>
/// <param name="RenderVersion">The page's <c>InteractiveSession.RenderVersion</c> that is on screen with it.</param>
/// <param name="ContentVersion">And its <c>RenderContentVersion</c>.</param>
internal readonly record struct WheelShift(RectangleF Part, bool IsFrame, PointF By, long RenderVersion, long ContentVersion)
{
    /// <summary>Whether <paramref name="part"/> is this one, but for what rounding made of it.</summary>
    public bool IsAt(RectangleF part) =>
        Math.Abs(part.X - Part.X) < 0.1f && Math.Abs(part.Y - Part.Y) < 0.1f &&
        Math.Abs(part.Width - Part.Width) < 0.1f && Math.Abs(part.Height - Part.Height) < 0.1f;

    /// <summary>
    /// Has what the box shows of its content drawn moved, in <paramref name="page"/>, the display list of the page that is
    /// scrolled by <paramref name="scroll"/>; null when the box is not in it, or is drawn in a way that this would change.
    /// </summary>
    /// <remarks>
    /// That is all that is clipped to the box inside of its border. It is there several times when something in the box is
    /// positioned, and of two of these in each other the inner one is it: the other is that of a box around it.
    /// </remarks>
    public DisplayList? ApplyTo(DisplayList page, PointF scroll)
    {
        WheelShift inView = this with { Part = new RectangleF(Part.X + scroll.X, Part.Y + scroll.Y, Part.Width, Part.Height) };
        IReadOnlyList<DisplayItem> items = page.Items;
        var starts = new HashSet<int>();
        var ends = new HashSet<int>();
        var clips = new Stack<int>();
        int transforms = 0;
        for (int index = 0; index < items.Count; index++)
        {
            switch (items[index])
            {
                case ClipItem clip:
                    if (transforms == 0 && clip.Polygon is null && inView.IsAt(clip.ClipRect))
                    {
                        starts.ExceptWith(clips);
                        starts.Add(index);
                    }

                    clips.Push(index);
                    break;
                case RestoreItem when clips.Count > 0:
                    int start = clips.Pop();
                    if (starts.Contains(start))
                    {
                        if (IsRound((ClipItem)items[start]) && !HasText(items, start, index))
                            return null;
                        ends.Add(index);
                    }

                    break;
                case TransformItem:
                    transforms++;
                    break;
                case RestoreTransformItem:
                    transforms--;
                    break;
            }
        }

        if (starts.Count == 0 || starts.Count != ends.Count)
            return null;

        var moved = new List<DisplayItem>(items.Count + (2 * starts.Count));
        for (int index = 0; index < items.Count; index++)
        {
            if (ends.Contains(index))
                moved.Add(new RestoreTransformItem());
            moved.Add(items[index]);
            if (starts.Contains(index))
                moved.Add(new TransformItem { Bounds = inView.Part, Matrix = [1, 0, 0, 1, By.X, By.Y] });
        }

        return new DisplayList { Items = moved };
    }

    // The renderer rounds off the corners of what holds no text, and would not with a transform in it.
    private static bool IsRound(ClipItem clip) =>
        clip.CornerNw > 0 || clip.CornerNe > 0 || clip.CornerSe > 0 || clip.CornerSw > 0;

    private static bool HasText(IReadOnlyList<DisplayItem> items, int start, int end)
    {
        for (int index = start; index < end; index++)
        {
            if (items[index] is DrawTextItem)
                return true;
        }

        return false;
    }
}
