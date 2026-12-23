using System.Drawing;
using Broiler.Graphics;
using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Text;
using Broiler.HTML.Core.Entities;
using Broiler.Layout.IR;
using Broiler.UI;
using Broiler.UI.Edit.Standard;
using HtmlContainer = Broiler.HTML.Image.HtmlContainer;

namespace Broiler.Browser;

/// <summary>
/// Makes HTML text form controls typeable by hosting a real Broiler.UI
/// <see cref="StandardEdit"/> over the box the HTML renderer paints.
/// </summary>
/// <remarks>
/// <para>
/// The HTML renderer paints <c>&lt;input&gt;</c> as ordinary boxes — a border, a
/// background and the <c>value</c> attribute as generated text. Nothing in that
/// pipeline owns a caret, a selection or a keyboard handler, so before this class
/// existed a page's fields were pixels: clicking one started a text selection and
/// typing went to the viewport's scroll shortcuts.
/// </para>
/// <para>
/// Rather than teach the renderer to edit text, the editable control is *hosted*:
/// clicking a text field places a <see cref="StandardEdit"/> — the same control the
/// address bar uses — over the field's border box and gives it session focus. That
/// buys caret, selection, clipboard, IME and password masking from Broiler.UI
/// instead of reimplementing them. The overlay is opaque and matches the renderer's
/// UA styling (see <c>CssDefaults</c>: 1px solid #767676, 1px 2px padding,
/// 13.3333px Arial), so it reads as the same control the page painted.
/// </para>
/// <para>
/// On commit the text is written back into the document through
/// <see cref="HtmlContainer.SetEditableInputValueAtDocumentPoint"/>, which updates
/// the <c>value</c> attribute and the generated text, so the painted field keeps
/// the typed text after the overlay goes away.
/// </para>
/// <para>
/// Which controls qualify is the renderer's call — this class hosts whatever
/// <see cref="HtmlContainer.GetEditableInputAtDocumentPoint"/> reports, today the text-like
/// <c>&lt;input&gt;</c> types (text, search, email, url, tel, number, password).
/// </para>
/// <para>
/// The renderer reports a field wherever the layout has it, even where the scrolled box around it
/// does not show it: a press beside the box edited a field that was out of view, and the overlay
/// was drawn over what is there. Only a field that is shown at the point is edited, and the overlay
/// is cut off where the field is (<see cref="DrawnBox"/>).
/// </para>
/// </remarks>
internal sealed class HtmlFormEditor
{
    /// <summary>UA default input border (<c>#767676</c>), so the overlay matches the painted box.</summary>
    private static readonly BColor UaInputBorder = BColor.FromArgb(0xFF, 0x76, 0x76, 0x76);

    private const string UaInputFontFamily = "Arial";
    private const double UaInputFontSize = 13.3333;
    private const double UaInputPaddingX = 2;
    private const double UaInputPaddingY = 1;

    private readonly UiElement _owner;
    private readonly StandardEdit _edit;
    private readonly HostedControl _host;
    private HtmlContainer? _container;
    private PointF _anchor;

    /// <summary>The field's box, in <see cref="_layout"/>.</summary>
    private DrawnBox? _box;

    /// <summary>The page's layout when it was last looked at for the field.</summary>
    private Fragment? _layout;

    public HtmlFormEditor(UiElement owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _edit = new StandardEdit
        {
            Visibility = UiVisibility.Collapsed,
            Font = new BFontStyle(UaInputFontFamily, UaInputFontSize),
            Background = BColor.White,
            BorderColor = UaInputBorder,
            FocusRing = BrowserPalette.Accent,
            PaddingX = UaInputPaddingX,
            PaddingY = UaInputPaddingY,
            CornerRadius = 0,
        };
        _edit.Submitted += (_, _) => Submit();
        _host = new HostedControl(_edit);
        _owner.AddChild(_host);
    }

    /// <summary>Raised after <see cref="Commit"/> wrote a value back into the document.</summary>
    public event EventHandler? Committed;

    /// <summary>
    /// Raised when the user pressed Enter in the hosted control, after its value has
    /// been committed. Carries the field's <c>id</c> and <c>name</c> so the host can
    /// find and submit the enclosing form.
    /// </summary>
    public event EventHandler<HtmlFormFieldSubmitEventArgs>? SubmitRequested;

    /// <summary>The <c>id</c> of the field being edited, empty when idle or unidentified.</summary>
    public string FieldId { get; private set; } = string.Empty;

    /// <summary>The hosted Broiler.UI control; the session focuses this while a field is being edited.</summary>
    public StandardEdit Editor => _edit;

    /// <summary>Whether a field is currently being edited.</summary>
    public bool IsActive { get; private set; }

    /// <summary>The <c>name</c> of the field being edited, empty when idle or unnamed.</summary>
    public string FieldName { get; private set; } = string.Empty;

    /// <summary>The <c>type</c> of the field being edited, empty when idle.</summary>
    public string FieldType { get; private set; } = string.Empty;

    /// <summary>The text currently in the hosted control.</summary>
    public string Text => _edit.Text;

    /// <summary>
    /// The hosted control's selection, in UTF-16 code units of its text: backward when the user marked
    /// it towards the start, so its caret is at <c>Start</c>.
    /// </summary>
    public (int Start, int End, bool Backward) Selection =>
        (_edit.SelectionStart, _edit.SelectionEnd, _edit.HasSelection && _edit.SelectionAnchor == _edit.SelectionEnd);

    /// <summary>Selects the text between <paramref name="start"/> and <paramref name="end"/>, clamped to the text.</summary>
    public void SetSelection(int start, int end)
    {
        int length = _edit.Text.Length;
        start = Math.Clamp(start, 0, length);
        end = Math.Clamp(end, start, length);
        _edit.SetSelection(start, end - start);
    }

    /// <summary>
    /// Starts editing the form control under <paramref name="viewportPoint"/> (a point in the
    /// viewport's own coordinate space, as produced by the viewport's pointer handling).
    /// Returns <c>false</c> — leaving any in-progress edit untouched — when no editable control
    /// is shown at the point.
    /// </summary>
    public bool TryBegin(HtmlContainer? container, PointF viewportPoint)
    {
        if (container is null || FieldAt(container, viewportPoint) is not var (field, box))
            return false;

        // Committing first keeps the previous field's text when the user clicks
        // straight from one input into another.
        if (IsActive)
            Commit();

        _container = container;
        _layout = container.LatestFragmentTree;
        _box = box;

        // The write-back is addressed by document point, so anchor on the box's
        // centre: it stays inside the control even after the value changes width.
        RectangleF rect = field.Rectangle;
        _anchor = new PointF(rect.X + (rect.Width / 2f), rect.Y + (rect.Height / 2f));

        FieldId = field.Id;
        FieldName = field.Name;
        FieldType = field.Type;
        _edit.IsPassword = string.Equals(field.Type, "password", StringComparison.OrdinalIgnoreCase);
        _edit.Text = field.Value;
        _edit.SetSelection(_edit.Text.Length, 0);
        _host.Visibility = UiVisibility.Visible;
        _edit.Visibility = UiVisibility.Visible;
        IsActive = true;
        return true;
    }

    /// <summary>
    /// The editable control that <paramref name="container"/> shows at <paramref name="viewportPoint"/>, the
    /// last in the document where several are, with its box; null when it shows none there.
    /// </summary>
    private static (FormInputElementData<RectangleF> Field, DrawnBox Box)? FieldAt(HtmlContainer container, PointF viewportPoint)
    {
        PointF point = new(viewportPoint.X - container.ScrollOffset.X, viewportPoint.Y - container.ScrollOffset.Y);
        foreach (DrawnBox box in Enumerable.Reverse(DrawnBox.Find(container.LatestFragmentTree, IsTextEntry)))
        {
            // The renderer knows the field by a point of the layout, which a transform draws somewhere else.
            if (box.InView.Contains(point) && box.Transform.TryInvert(out CssTransform back) &&
                container.GetEditableInputAtDocumentPoint(back.Map(point.X, point.Y)) is { } field &&
                box.IsAt(field.Rectangle))
            {
                return (field, box);
            }
        }

        return null;
    }

    private static bool IsTextEntry(Fragment fragment) =>
        string.Equals(fragment.Style.TagName, "input", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(fragment.Style.TagName, "textarea", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Writes the typed text back into the document and stops editing. Returns
    /// <c>true</c> when a value was written.
    /// </summary>
    public bool Commit()
    {
        if (!IsActive)
            return false;

        HtmlContainer? container = _container;
        string text = _edit.Text;
        PointF anchor = _anchor;
        Reset();

        bool written = container?.SetEditableInputValueAtDocumentPoint(anchor, text) == true;
        if (written)
            Committed?.Invoke(this, EventArgs.Empty);

        return written;
    }

    /// <summary>
    /// Commits the typed text and asks the host to submit the enclosing form —
    /// what pressing Enter in a text control does.
    /// </summary>
    public void Submit()
    {
        if (!IsActive)
            return;

        // Commit resets the field identity, so capture it first.
        string id = FieldId;
        string name = FieldName;
        Commit();
        SubmitRequested?.Invoke(this, new HtmlFormFieldSubmitEventArgs(id, name));
    }

    /// <summary>Stops editing and discards the typed text.</summary>
    public void Cancel() => Reset();

    /// <summary>Whether the field being edited is the one at <paramref name="documentPoint"/>, a point in document coordinates.</summary>
    public bool Covers(PointF documentPoint) => _box?.Drawn.Contains(documentPoint) == true;

    /// <summary>
    /// Puts <paramref name="text"/> back in the hosted control, the caret at its end: what the field
    /// held before a change the page cancelled.
    /// </summary>
    public void SetText(string text)
    {
        if (!IsActive)
            return;

        _edit.Text = text;
        _edit.SetSelection(text.Length, 0);
    }

    /// <summary>
    /// Places the hosted control over its field for the current viewport transform.
    /// <paramref name="scrollY"/> is the viewport's scroll position in viewport
    /// units, matching the transform the renderer's display list is replayed under.
    /// </summary>
    public void UpdateViewport(BRect viewportBounds, double zoom, double scrollY)
    {
        if (!IsActive)
            return;

        // A page is laid out again while its field is edited, and can show more or less of the field then.
        if (_box is { LaidOut: var rect } && _container?.LatestFragmentTree is { } layout && !ReferenceEquals(layout, _layout))
        {
            _layout = layout;
            _box = DrawnBox.Find(layout, IsTextEntry).FindLast(box => box.IsAt(rect)) ?? _box;
        }

        if (zoom > 0)
        {
            _edit.Font = new BFontStyle(UaInputFontFamily, UaInputFontSize * zoom);
            _edit.PaddingX = UaInputPaddingX * zoom;
            _edit.PaddingY = UaInputPaddingY * zoom;
        }

        // A field scrolled out of view must neither paint nor swallow pointer input.
        if (!_host.Place(_box, viewportBounds, zoom, scrollY))
            Hide();
    }

    private void Reset()
    {
        IsActive = false;
        _container = null;
        _layout = null;
        _box = null;
        _anchor = PointF.Empty;
        FieldId = string.Empty;
        FieldName = string.Empty;
        FieldType = string.Empty;
        _edit.Text = string.Empty;
        _edit.IsPassword = false;
        Hide();
    }

    /// <summary>
    /// Takes the overlay out of the tree's visible set. An open context menu goes
    /// with it: a hidden control receives no input, so a menu left open would hold
    /// the session's input capture with nothing able to dismiss it.
    /// </summary>
    private void Hide()
    {
        _edit.CloseContextMenu();
        _host.Hide();
    }
}

/// <summary>
/// Identifies the field a submission was requested from, so the host can locate the
/// enclosing form in the page's document.
/// </summary>
internal sealed class HtmlFormFieldSubmitEventArgs(string fieldId, string fieldName) : EventArgs
{
    public string FieldId { get; } = fieldId ?? string.Empty;

    public string FieldName { get; } = fieldName ?? string.Empty;
}
