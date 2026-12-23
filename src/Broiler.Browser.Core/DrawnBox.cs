using System.Drawing;
using Broiler.CSS;
using Broiler.Layout.IR;

namespace Broiler.Browser;

/// <summary>
/// A box of a laid-out page as the page shows it: where its transforms draw it, and what the boxes around it cut
/// off of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the window asks.</b> The renderer cuts off what it draws at the edge of every box that clips. The controls
/// the window lays over the page (<see cref="HostedControl"/>) and the documents of its frames
/// (<see cref="FrameCompositor"/>) are not in its display list, so the window has to cut them off itself. It did not:
/// in a scrolled box, those that were out of its view were drawn over what is above and below the box, and could be
/// pressed there.
/// </para>
/// <para>
/// <b>Which boxes cut off another</b> (CSS 2.1 §11.1.1; measured in Chromium): those that clip on its chain of
/// containing blocks. An absolutely positioned box is therefore not cut off by one between it and the positioned box it
/// is placed in, and a fixed one only by a box that is transformed or contains its paint, and by what clips that. The
/// bridge's hit test goes by the same rule, so what can be seen is what a press reaches.
/// </para>
/// <para>
/// <b>Transforms count,</b> because a form is slid through a box with them as well: what the layout has beside the box
/// can be in view, and what it has inside can be out of it. One that the layout does not resolve
/// (<see cref="CssTransform"/>: a <c>translate3d()</c>, say) leaves open where its content is drawn, so nothing around
/// it cuts that off.
/// </para>
/// </remarks>
/// <param name="Fragment">The box as the layout has it.</param>
/// <param name="Transform">Takes a point of the layout to where it is drawn on the page.</param>
/// <param name="Clip">What the boxes around it show, on the page as drawn; <see langword="null"/> when none cuts anything off.</param>
internal sealed record DrawnBox(Fragment Fragment, CssTransform Transform, RectangleF? Clip)
{
    /// <summary>The box in the layout, as <c>HtmlContainer.GetElementRectangle</c> answers it: of one on several lines, the part on the first.</summary>
    public RectangleF LaidOut => Fragment.InlineRects is { Count: > 0 } lines ? lines[0] : Fragment.Bounds;

    /// <summary>The box where it is drawn, all of it.</summary>
    public RectangleF Drawn => Transform.MapBounds(LaidOut);

    /// <summary>What can be seen of the box where it is drawn; empty when all of it is cut off.</summary>
    public RectangleF InView => Clip is { } clip ? RectangleF.Intersect(Drawn, clip) : Drawn;

    /// <summary>
    /// Whether this is the box the renderer answered <paramref name="rectangle"/> for. The height is left out: the
    /// renderer has it as declared, and a fragment as it was laid out.
    /// </summary>
    public bool IsAt(RectangleF rectangle) => LaidOut.Location == rectangle.Location && LaidOut.Width == rectangle.Width;

    /// <summary>
    /// The boxes of the laid-out <paramref name="page"/> that are <paramref name="wanted"/>, in the order of the
    /// document, those that are not displayed included; none for a page without a layout.
    /// </summary>
    public static List<DrawnBox> Find(Fragment? page, Predicate<Fragment> wanted)
    {
        List<DrawnBox> found = [];
        if (page is not null)
            Collect(page, Surroundings.Window, wanted, found);

        return found;
    }

    private static void Collect(Fragment fragment, Surroundings around, Predicate<Fragment> wanted, List<DrawnBox> found)
    {
        ComputedStyle style = fragment.Style;

        // What is in the top layer belongs to the window, wherever it stands in the document.
        if (fragment.TopLayerOrder is not null)
            around = Surroundings.Window;

        RectangleF? clip = style.Position switch
        {
            "fixed" => around.Fixed,
            "absolute" => around.Absolute,
            _ => around.Flow,
        };

        // Neither a transform nor containment applies to an inline box of text.
        bool isInline = style.Display == "inline";
        CssTransform transform = around.Transform;
        if (!isInline && !string.IsNullOrEmpty(style.Transform) && style.Transform != "none")
        {
            if (CssTransform.TryResolve(style.Transform, fragment.Bounds, out CssTransform own))
                transform = transform.Concat(own.AboutOrigin(CssTransformOrigin.Resolve(style.TransformOrigin, fragment.Bounds, initialIsBoxCorner: false)));
            else
                clip = null;
        }

        if (wanted(fragment))
            found.Add(new DrawnBox(fragment, transform, clip));

        RectangleF? content = clip;
        if (ClipsContent(style))
        {
            RectangleF edge = transform.MapBounds(ClipEdge(fragment));
            content = clip is { } outer ? RectangleF.Intersect(outer, edge) : edge;
        }

        // By the rule the layout places them by.
        bool holdsFixed = !isInline && CssContainingBlock.CreatedByTransformContainOrWillChange(style.Transform, style.Contain, willChange: null);
        Surroundings inside = new(
            Flow: content,
            Absolute: holdsFixed || style.Position != "static" ? content : around.Absolute,
            Fixed: holdsFixed ? content : around.Fixed,
            transform);
        foreach (Fragment child in fragment.Children)
            Collect(child, inside, wanted, found);
    }

    /// <summary>
    /// Whether a box cuts off what goes over its edge: by its <c>overflow</c>, or because it contains its paint (CSS
    /// Containment 2 §3.3). Neither applies to an inline box of text, nor to the rows and columns of a table; the
    /// layout gives none of them a size, so taken for one that clips, they would hide all that is in them.
    /// </summary>
    private static bool ClipsContent(ComputedStyle style)
    {
        if (style.Display is "inline" or "table-row" or "table-row-group" or "table-header-group" or "table-footer-group"
            or "table-column" or "table-column-group")
        {
            return false;
        }

        // `visible` on one axis beside a value that scrolls on the other computes to `auto` (CSS Overflow 3 §3.1).
        return style.Overflow == "clip" || HasAny(style.Overflow, "hidden", "auto", "scroll")
            || HasAny(style.Contain, "paint", "strict", "content");
    }

    /// <summary>
    /// The edge a box cuts off at: that of its padding box, and further out by its <c>overflow-clip-margin</c> when it
    /// clips without scrolling (CSS Overflow 4 §4).
    /// </summary>
    private static RectangleF ClipEdge(Fragment fragment)
    {
        RectangleF box = fragment.Bounds;
        BoxEdges border = fragment.Border;
        RectangleF edge = RectangleF.FromLTRB(
            box.Left + (float)border.Left, box.Top + (float)border.Top, box.Right - (float)border.Right, box.Bottom - (float)border.Bottom);

        if (!HasAny(fragment.Style.Overflow, "hidden", "auto", "scroll"))
        {
            float margin = (float)fragment.Style.OverflowClipMargin;
            edge.Inflate(margin, margin);
        }

        return edge;
    }

    /// <summary>Whether one of the keywords of <paramref name="value"/> is among <paramref name="keywords"/>.</summary>
    private static bool HasAny(string? value, params ReadOnlySpan<string> keywords)
    {
        foreach (Range word in value.AsSpan().Split(' '))
        {
            foreach (string keyword in keywords)
            {
                if (value.AsSpan(word).SequenceEqual(keyword))
                    return true;
            }
        }

        return false;
    }

    /// <summary>What holds for the boxes inside another.</summary>
    /// <param name="Flow">What is shown of those in the flow, and those moved within it.</param>
    /// <param name="Absolute">What is shown of absolutely positioned ones.</param>
    /// <param name="Fixed">What is shown of fixed ones.</param>
    /// <param name="Transform">What they are drawn with, apart from their own transform.</param>
    private readonly record struct Surroundings(RectangleF? Flow, RectangleF? Absolute, RectangleF? Fixed, CssTransform Transform)
    {
        public static Surroundings Window { get; } = new(null, null, null, CssTransform.Identity);
    }
}
