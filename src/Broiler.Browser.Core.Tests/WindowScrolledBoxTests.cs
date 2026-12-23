using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Imaging;
using Broiler.UI;
using Broiler.UI.CheckBox;
using Broiler.UI.ComboBox;
using Broiler.UI.ListView;
using Broiler.UI.RadioButton;
using static Broiler.Browser.Core.Tests.LoopbackHttpServer;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// A form in a scrolled box looks and is used as in Chromium: a control that is not in the box's view is neither drawn
/// nor pressed, and of one at its edge only what is in view.
/// </summary>
/// <remarks>
/// <para>
/// The window draws a page's checkboxes, radio buttons, drop-downs, lists and file inputs with controls of its own, over
/// the page, and a field being typed in with an editor. It looked at its own viewport alone, and drew those that were
/// out of the box's view over what is above and below the box, where a press reached them too.
/// </para>
/// <para>
/// In every page the box shows the page from 62 to 162, down from its top, inside a border of two pixels. A box is
/// scrolled by the attribute the bridge says it with to the layout. Where a press goes at which pixel was measured in
/// Chromium 159, with the same boxes and a real mouse.
/// </para>
/// </remarks>
public class WindowScrolledBoxTests
{
    private const string Checkbox = """<input type="checkbox">""";
    private const string Radio = """<input type="radio">""";
    private const string File = """<input type="file">""";
    private const string DropDown = "<select><option>a</option><option>b</option></select>";
    private const string List = "<select multiple><option>a</option><option>b</option></select>";

    private const string Styles = """
        body { margin: 0; background: rgb(200, 220, 240) }
        .box { position: absolute; left: 40px; top: 60px; width: 300px; height: 100px; border: 2px solid rgb(170, 0, 0); background: rgb(255, 238, 221); overflow: auto }
        .box > div { position: relative; height: 400px }
        .box > div > * { position: absolute; left: 10px }
        .box input, .box select { display: block; width: 40px; height: 40px; margin: 0; box-sizing: border-box }
        """;

    /// <summary>Across the middle of the controls, which start at 52.</summary>
    private const int X = 72;

    /// <summary>
    /// Two controls at the edges of a box that is scrolled by 30, at 42 and at 142, are drawn from 62 and up to 162:
    /// down the middle of them, the page has its own colour above and below the box, and the box its border.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData(Checkbox)]
    [InlineData(Radio)]
    [InlineData(File)]
    [InlineData(DropDown)]
    [InlineData(List)]
    public void A_Control_Is_Drawn_Up_To_The_Edges_Of_The_Box(string control)
    {
        using var window = Open(TwoAtTheEdges(control));

        AssertNothingBesideTheBox(window);
        Assert.NotEqual("box", ColorAt(window, X, 62));
        Assert.NotEqual("box", ColorAt(window, X, 161));
    }

    /// <summary>
    /// A press reaches the same two controls at 62 and at 161, the first and the last pixel the box shows. One on its
    /// border, or further out where the rest of a control would be, reaches neither.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData(Checkbox)]
    [InlineData(Radio)]
    [InlineData(File)]
    [InlineData(DropDown)]
    [InlineData(List)]
    public void A_Press_Reaches_A_Control_Where_The_Box_Shows_It(string control)
    {
        foreach (int y in new[] { 50, 61, 162, 175 })
        {
            using var window = Open(TwoAtTheEdges(control));
            var used = Watch(window);
            Click(window, X, y);
            Assert.True(!used(0) && !used(1), $"A press at {y} reached a control that is not in view there.");
        }

        foreach (var (y, reached) in new[] { (62, 0), (161, 1) })
        {
            using var window = Open(TwoAtTheEdges(control));
            var used = Watch(window);
            Click(window, X, y);
            Assert.True(used(reached), $"A press at {y} did not reach the control that is in view there.");
            Assert.False(used(1 - reached));
        }
    }

    /// <summary>A press on the part of a control that is in view does nothing when it is let go where the rest of it would be.</summary>
    [Theory(Timeout = 600000)]
    [InlineData(Checkbox)]
    [InlineData(Radio)]
    [InlineData(File)]
    public void A_Press_Let_Go_Beside_The_Box_Does_Nothing(string control)
    {
        using var window = Open(TwoAtTheEdges(control));
        var used = Watch(window);

        window.Drag(At(window, X, 150), At(window, X, 175));
        Assert.False(used(1));

        window.Drag(At(window, X, 150), At(window, X, 155));
        Assert.True(used(1));
    }

    /// <summary>
    /// The page and the window agree on a press beside the box: the page hears it as one on what is there, and the
    /// window's checkbox is not ticked when the page's is not.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void The_Page_And_The_Window_Agree_On_What_Is_Pressed()
    {
        // The page changes nothing before the second press: it is drawn again then, with the checkbox as the page has it.
        using var window = Open(
            """<p id="out" style="position: absolute; left: 0; top: 300px">out:</p>""" +
            """<div class="box"><div><input type="checkbox" id="c" style="top: 80px"></div></div>""" +
            "<script>var heard = ''; document.addEventListener('click', function (e) { heard += e.target.id === 'c' ? 'c' : 'x';" +
            " if (heard.length === 2) document.getElementById('out').textContent += heard; });</script>");
        var checkbox = Assert.IsAssignableFrom<UiCheckBox>(Assert.Single(window.HostedControls));

        Click(window, X, 175);
        Assert.False(checkbox.IsChecked);

        Click(window, X, 150);
        Assert.Equal("out:xc", window.Run("out:").Run.Text);
        Assert.True(checkbox.IsChecked);
    }

    /// <summary>
    /// In a box in a box, each cuts off: the inner one, at 132 to 192, the control that it is scrolled past, and the
    /// outer one that and the next.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void A_Box_In_A_Box_Cuts_Off_At_Both()
    {
        using var window = Open(
            """<div class="box" data-broiler-scroll-top="30"><div>""" +
            """<div data-broiler-scroll-top="10" style="overflow: auto; left: 0; top: 100px; width: 200px; height: 60px"><div style="position: relative; height: 200px">""" +
            """<input type="checkbox" style="position: absolute; left: 10px; top: 0">""" +
            """<input type="checkbox" style="position: absolute; left: 60px; top: 20px">""" +
            """<input type="checkbox" style="position: absolute; left: 110px; top: 45px">""" +
            "</div></div></div></div>");

        Assert.Equal([new BRect(52, 132, 40, 30), new BRect(102, 142, 40, 20), BRect.Empty], window.HostedControls.Select(control => InView(window, control)));
        AssertNothingBesideTheBox(window);
    }

    /// <summary>
    /// Each instance of a component has its controls over its own elements, cut off by its own box, though the elements of
    /// all of them have the same ids. The controls of all were laid over the first one's.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void Each_Instance_Of_A_Component_Has_Its_Own_Controls()
    {
        using var window = Open(
            """<my-form style="display: block; position: absolute; left: 0; top: 0"></my-form>""" +
            """<my-form style="display: block; position: absolute; left: 400px; top: 0"></my-form><script>""" +
            "customElements.define('my-form', class extends HTMLElement { constructor() { super(); this.attachShadow({ mode: 'open' }).innerHTML = " +
            $"'<style>{Styles.ReplaceLineEndings(" ")}</style><div class=\"box\"><div><input type=\"checkbox\" id=\"c\" style=\"top: 80px\"></div></div>'; }} }});</script>");

        Assert.Equal([new BRect(52, 142, 40, 20), new BRect(452, 142, 40, 20)], window.HostedControls.Select(control => InView(window, control)));
        Assert.Same(window.HostedControls[0], window.Session.HitTest(At(window, X, 161)));
        Assert.Same(window.HostedControls[1], window.Session.HitTest(At(window, 400 + X, 161)));
        Assert.DoesNotContain(window.Session.HitTest(At(window, 400 + X, 162)), window.HostedControls);
    }

    /// <summary>A frame in a scrolled box is drawn up to the edges of the box as well, with the controls in it.</summary>
    [Fact(Timeout = 600000)]
    public void A_Frame_Is_Drawn_Up_To_The_Edges_Of_The_Box()
    {
        using var window = Open(
            """<div class="box" data-broiler-scroll-top="30"><div><iframe style="top: 0; width: 200px; height: 200px; border: 0" """ +
            """srcdoc="<body style='margin: 0; background: green'><input type='checkbox' style='display: block; margin: 0 0 0 10px; width: 20px; height: 200px'>"></iframe></div></div>""");

        AssertNothingBesideTheBox(window);
        Assert.NotEqual("box", ColorAt(window, X, 62));
        Assert.NotEqual("box", ColorAt(window, X, 161));
    }

    /// <summary>
    /// The steps of a form that slides through a box: the one in view has its control where it is drawn, and the others
    /// have none. The window went by where the layout has them, which is not where the transform draws them: it drew the
    /// first step's control over the second step, and the second's beside the box.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void A_Form_That_Slides_Through_A_Box_Shows_The_Step_In_View()
    {
        using var window = Open(
            """<p id="out" style="position: absolute; left: 0; top: 300px">out:</p>""" +
            """<div class="box" style="overflow: hidden"><div style="width: 900px; transform: translateX(-300px)">""" +
            """<input type="checkbox" id="one" style="top: 80px"><input type="checkbox" id="two" style="left: 310px; top: 80px"><input type="checkbox" id="three" style="left: 610px; top: 80px"></div></div>""" +
            "<script>document.addEventListener('click', function (e) { document.getElementById('out').textContent += e.target.id; });</script>");

        Assert.Equal([BRect.Empty, new BRect(52, 142, 40, 20), BRect.Empty], window.HostedControls.Select(control => InView(window, control)));
        AssertNothingBesideTheBox(window);

        Click(window, X, 150);
        Assert.Equal("out:two", window.Run("out:").Run.Text);
        Assert.Equal([false, true, false], window.HostedControls.Cast<UiCheckBox>().Select(static control => control.IsChecked));
    }

    /// <summary>
    /// A field at the edge of the box is typed in where it is in view, with the editor cut off as the field is. A press
    /// where the rest of it would be, or a field that is out of view, starts no editing.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void A_Field_Is_Typed_In_Where_The_Box_Shows_It()
    {
        using var window = Open(TwoAtTheEdges("<input>"));

        foreach (int y in new[] { 50, 175 })
        {
            Click(window, X, y);
            window.Type("a");
            window.Settle();
            Assert.DoesNotContain(window.Texts(), static text => text.Text == "a");
        }

        Click(window, X, 150);
        window.Type("b");
        window.Settle();
        Assert.Contains(window.Texts(), static text => text.Text == "b");
        AssertNothingBesideTheBox(window);
    }

    /// <summary>
    /// A field that is out of view when a script focuses it has no editor over what is beside the box, and what is typed
    /// is not lost: the page puts it in the field.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void What_Is_Typed_In_A_Field_Out_Of_View_Reaches_The_Page()
    {
        using var window = Open(
            """<p id="out" style="position: absolute; left: 0; top: 300px">out:</p>""" +
            """<button id="go" style="position: absolute; left: 400px; top: 60px; width: 80px; height: 30px">Go</button>""" +
            """<div class="box"><div><input id="field" style="top: 120px"></div></div>""" +
            "<script>var field = document.getElementById('field'); document.getElementById('go').addEventListener('click', function () { field.focus(); });" +
            "field.addEventListener('input', function () { document.getElementById('out').textContent = 'out:' + field.value; });</script>");

        Click(window, 440, 75);
        window.Type("ab");
        window.Settle();

        Assert.Equal("out:ab", window.Run("out:").Run.Text);
        AssertNothingBesideTheBox(window);
    }

    /// <summary>The list of a drop-down opens over what is below the box, and an option is chosen there.</summary>
    [Fact(Timeout = 600000)]
    public void The_List_Of_A_Drop_Down_Is_Not_Cut_Off()
    {
        using var window = Open(TwoAtTheEdges(DropDown));
        var dropDown = Assert.IsAssignableFrom<UiComboBox>(window.HostedControls[1]);

        Click(window, X, 150);
        Assert.True(dropDown.IsDropDownOpen);
        BRect list = dropDown.OverlayBounds;
        Assert.True(list.Top - window.PageArea.Top >= 164);
        Assert.NotEqual("page", ColorAt(window, X, (int)(list.Top - window.PageArea.Top) + 5));

        window.Click(list.Left + 10, list.Bottom - 5);
        window.Settle();
        Assert.False(dropDown.IsDropDownOpen);
        Assert.Equal(1, dropDown.SelectedIndex);
    }

    /// <summary>A control stays over its own element when a script puts a field before it: it is found by its place among them.</summary>
    [Fact(Timeout = 600000)]
    public void A_Control_Stays_On_Its_Element_When_A_Field_Is_Added_Before_It()
    {
        using var window = Open(
            """<button id="add" style="position: absolute; left: 400px; top: 60px; width: 80px; height: 30px">Add</button>""" +
            """<div class="box"><div><input type="checkbox" style="top: 20px"></div></div><script>""" +
            "document.getElementById('add').addEventListener('click', function () { var field = document.createElement('input');" +
            "field.setAttribute('style', 'position: absolute; left: 400px; top: 200px'); document.body.insertBefore(field, document.body.firstChild); });</script>");
        UiElement checkbox = Assert.Single(window.HostedControls);
        BRect place = InView(window, checkbox);
        Assert.Equal(new BRect(52, 82, 40, 40), place);

        Click(window, 440, 75);

        Assert.Same(checkbox, Assert.Single(window.HostedControls));
        Assert.Equal(place, InView(window, checkbox));
    }

    /// <summary>
    /// The layout has no boxes for what <c>content-visibility: hidden</c> skips. A control in there is hidden, and those
    /// after it are on their elements all the same.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void A_Control_That_Is_Skipped_Is_Hidden_And_Moves_No_Other()
    {
        using var window = Open(
            """<div style="content-visibility: hidden; height: 50px"><input type="checkbox"></div>""" +
            """<div class="box"><div><input type="checkbox" style="top: 80px"></div></div>""");

        Assert.Equal([BRect.Empty, new BRect(52, 142, 40, 20)], window.HostedControls.Select(control => InView(window, control)));
    }

    private static string TwoAtTheEdges(string control) =>
        $"""<div class="box" data-broiler-scroll-top="30"><div><div style="top: 10px">{control}</div><div style="top: 110px">{control}</div></div></div>""";

    private static TestWindow Open(string body)
    {
        using var server = new LoopbackHttpServer();
        server.Map("/page", Reply.Text($"<!DOCTYPE html><html><head><style>{Styles}</style></head><body>{body}</body></html>"));
        var window = new TestWindow(server.Url("/page"));
        window.Settle();
        return window;
    }

    private static BPoint At(TestWindow window, double x, double y) => new(window.PageArea.Left + x, window.PageArea.Top + y);

    private static void Click(TestWindow window, double x, double y)
    {
        BPoint at = At(window, x, y);
        window.Click(at.X, at.Y);
        window.Settle();
    }

    /// <summary>Tells of each control whether the user has used it since: ticked it, opened it, chosen something in it, or had a file asked for.</summary>
    private static Func<int, bool> Watch(TestWindow window)
    {
        List<string> asked = [];
        window.ChooseFile = pick => { asked.Add(pick.ControlId); return null; };
        IReadOnlyList<UiElement> controls = window.HostedControls;
        return index => controls[index] switch
        {
            UiCheckBox checkbox => checkbox.IsChecked == true,
            UiRadioButton radio => radio.IsChecked,
            UiComboBox dropDown => dropDown.IsDropDownOpen,
            UiListView list => list.SelectedItemIds.Count > 0,
            _ => asked.Contains($"{HtmlPostProcessor.SyntheticIdPrefix}{index}"),
        };
    }

    /// <summary>What can be seen of a control, on the page; empty when it is hidden.</summary>
    private static BRect InView(TestWindow window, UiElement control)
    {
        BRect seen = control.GetVisibleBounds();
        return seen.IsEmpty ? BRect.Empty : new(seen.Left - window.PageArea.Left, seen.Top - window.PageArea.Top, seen.Width, seen.Height);
    }

    /// <summary>Down the middle of the controls, the page has its own colour above and below the box, and the box its border.</summary>
    private static void AssertNothingBesideTheBox(TestWindow window)
    {
        using BBitmap picture = window.Picture();
        for (int y = 0; y < 260; y++)
        {
            string? expected = y is < 60 or >= 164 ? "page" : y is < 62 or >= 162 ? "border" : null;
            if (expected is not null)
                Assert.True(expected == ColorAt(picture, window, X, y), $"At {y} there is {ColorAt(picture, window, X, y)}, and not the {expected}.");
        }
    }

    private static string ColorAt(TestWindow window, int x, int y)
    {
        using BBitmap picture = window.Picture();
        return ColorAt(picture, window, x, y);
    }

    private static string ColorAt(BBitmap picture, TestWindow window, int x, int y)
    {
        BColor color = picture.GetPixel((int)window.PageArea.Left + x, (int)window.PageArea.Top + y);
        return (color.R, color.G, color.B) switch
        {
            (200, 220, 240) => "page",
            (170, 0, 0) => "border",
            (255, 238, 221) => "box",
            _ => $"rgb({color.R}, {color.G}, {color.B})",
        };
    }
}
