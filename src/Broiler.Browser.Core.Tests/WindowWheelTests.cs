using Broiler.Graphics.Geometry;
using Broiler.Input.Mouse;
using Broiler.UI;
using Broiler.UI.Menu.Standard;
using static Broiler.Browser.Core.Tests.LoopbackHttpServer;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// The wheel scrolls the box or the frame under the pointer, and the page when neither can go that way: every turn
/// scrolled the page before, whatever was under the pointer. A notch is 60 pixels.
/// </summary>
public class WindowWheelTests
{
    // Rows of 40 pixels, each with its number in it.
    private static string Rows(string name, int count) =>
        string.Concat(Enumerable.Range(0, count).Select(i => $"<div style=\"height: 40px\">{name}{i}</div>"));

    // A box of 200 by 200 pixels at the top left of a page that is longer than the window.
    private static string Page(string box, string rest = "", string script = "var ready = 1;") => $$"""
        <!DOCTYPE html><html><head><style>body { margin: 0 } #b { width: 200px; height: 200px; overflow: auto }</style></head><body>
        {{box}}<div style="height: 60px">below</div>{{rest}}<div style="height: 3000px"></div>
        {{(script.Length > 0 ? $"<script>{script}</script>" : "")}}</body></html>
        """;

    private static readonly string Box = $"<div id=\"b\">{Rows("row", 20)}</div>";

    private static void With(string page, Action<TestWindow> look, Action<string>? copyText = null)
    {
        using var server = new LoopbackHttpServer();
        server.Map("/page", Reply.Text(page));
        using var window = new TestWindow(server.Url("/page"), copyText);
        window.Settle();
        look(window);
    }

    private static double Top(TestWindow window, string marker) => window.Run(marker).At.Y - window.PageArea.Top;

    private static void Turn(TestWindow window, double notches, double x = 50, double y = 50, MouseWheelAxis axis = MouseWheelAxis.Vertical) =>
        window.Wheel(window.PageArea.Left + x, window.PageArea.Top + y, notches, axis);

    [Fact(Timeout = 600000)]
    public void A_Box_Under_The_Pointer_Scrolls_And_The_Page_Does_Not() => With(Page(Box), window =>
    {
        double row = Top(window, "row4"), below = Top(window, "below");

        Turn(window, -1);
        window.Settle();
        Assert.Equal((row - 60, below), (Top(window, "row4"), Top(window, "below")));

        Turn(window, 1);
        window.Settle();
        Assert.Equal((row, below), (Top(window, "row4"), Top(window, "below")));
    });

    /// <summary>On a page without a script too, which had nothing that could scroll a box.</summary>
    [Fact(Timeout = 600000)]
    public void A_Box_Scrolls_On_A_Page_Without_Scripts() => With(Page(Box, script: ""), window =>
    {
        double row = Top(window, "row4");
        Turn(window, -1);
        window.Settle();
        Assert.Equal(row - 60, Top(window, "row4"));
    });

    [Fact(Timeout = 600000)]
    public void A_Frame_Under_The_Pointer_Scrolls() => With(
        Page($"<iframe style=\"display: block; border: 0; width: 200px; height: 200px\" srcdoc=\"<body style='margin: 0'>{Rows("row", 20).Replace('"', '\'')}\"></iframe>"), window =>
        {
            double row = Top(window, "row4"), below = Top(window, "below");
            Turn(window, -1);
            window.Settle();
            Assert.Equal((row - 60, below), (Top(window, "row4"), Top(window, "below")));
        });

    /// <summary>A list that comes to its end does not take the page along, until the wheel has rested.</summary>
    [Fact(Timeout = 600000)]
    public void The_Page_Waits_Until_The_Wheel_Has_Rested() => With(Page($"<div id=\"b\">{Rows("row", 7)}</div>"), window =>
    {
        double last = Top(window, "row6"), below = Top(window, "below");
        for (int turn = 0; turn < 4; turn++)
            Turn(window, -1);
        window.Settle();
        Assert.Equal((last - 80, below), (Top(window, "row6"), Top(window, "below")));

        window.LetTheWheelRest();
        Turn(window, -1);
        window.Settle();
        Assert.Equal((last - 140, below - 60), (Top(window, "row6"), Top(window, "below")));
    });

    /// <summary>A page that is on its way is not held up by a box that comes under the pointer.</summary>
    [Fact(Timeout = 600000)]
    public void A_Page_In_Motion_Passes_A_Box() => With(Page("<div style=\"height: 100px\">top</div>", Box), window =>
    {
        double below = Top(window, "below"), row = Top(window, "row0");
        for (int turn = 0; turn < 3; turn++)
            Turn(window, -1);
        window.Settle();
        Assert.Equal((below - 180, row - 180), (Top(window, "below"), Top(window, "row0")));

        window.LetTheWheelRest();
        Turn(window, -1);
        window.Settle();
        Assert.Equal((below - 180, row - 240), (Top(window, "below"), Top(window, "row0")));
    });

    [Fact(Timeout = 600000)]
    public void A_Script_Can_Keep_The_Wheel_For_Itself() => With(
        Page(Box, script: "document.getElementById('b').addEventListener('wheel', function (e) { e.preventDefault(); this.nextElementSibling.textContent = 'delta ' + e.deltaY + ' ' + e.wheelDelta; })"), window =>
        {
            double row = Top(window, "row4");
            Turn(window, -1);
            window.Settle();
            Assert.Equal(row, Top(window, "row4"));
            Assert.Contains("delta60-120", string.Concat(window.Texts().Select(static t => t.Text)));
        });

    /// <summary>A page that holds its scroll while something is open over it stays, as in a browser.</summary>
    [Fact(Timeout = 600000)]
    public void A_Page_That_Does_Not_Scroll_Stays() => With(Page("<style>body { overflow: hidden }</style>"), window =>
    {
        double below = Top(window, "below");
        Turn(window, -1);
        window.Settle();
        Assert.Equal(below, Top(window, "below"));
    });

    [Fact(Timeout = 600000)]
    public void A_Wheel_That_Tilts_Scrolls_A_Box_Across() => With(
        Page("<div id=\"b\"><div style=\"width: 900px\"><p style=\"margin: 0 0 0 150px\">far</p></div></div>"), window =>
        {
            double far = window.Run("far").At.X;
            Turn(window, 1, axis: MouseWheelAxis.Horizontal);
            window.Settle();
            Assert.Equal(far - 60, window.Run("far").At.X);
        });

    /// <summary>The page is drawn once for all the turns that came before the frame.</summary>
    [Fact(Timeout = 600000)]
    public void Turns_Between_Two_Frames_Add_Up() => With(Page(Box), window =>
    {
        double row = Top(window, "row9");
        Turn(window, -1);
        Turn(window, -1);
        Turn(window, -1);
        Assert.Equal(row, Top(window, "row9"));
        window.Paint();
        Assert.Equal(row - 180, Top(window, "row9"));
    });

    /// <summary>
    /// A turn is drawn without laying the page out again, for a box and for a frame: that takes seconds on a large page, for
    /// every turn. The page is laid out again when a script changes it for the scroll.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void A_Turn_Is_Drawn_Without_Another_Layout()
    {
        const string frame = "<iframe style=\"display: block; border: 0; width: 200px; height: 200px\" srcdoc=\"<body style='margin: 0'>@</body>\"></iframe>";
        foreach (string box in new[] { Box, frame.Replace("@", Rows("row", 20).Replace('"', '\'')) })
        {
            With(Page(box), window =>
            {
                double row = Top(window, "row9");
                object? layout = window.PageLayout;
                Assert.NotNull(layout);
                for (int turn = 1; turn <= 3; turn++)
                {
                    Turn(window, -1);
                    window.Settle();
                    Assert.Equal((row - (60 * turn), true), (Top(window, "row9"), ReferenceEquals(layout, window.PageLayout)));
                }
            });
        }

        With(Page(Box, script: "document.getElementById('b').onscroll = function () { this.nextElementSibling.textContent = 'at' + this.scrollTop; }"), window =>
        {
            double row = Top(window, "row9");
            Turn(window, -1);
            window.Settle();
            Assert.Equal(row - 60, Top(window, "row9"));
            Assert.Contains("at60", window.Texts().Select(static t => t.Text));
        });
    }

    /// <summary>A press right after a turn, before the page is laid out again, goes to what is drawn there: a link is followed.</summary>
    [Fact(Timeout = 600000)]
    public void A_Link_Is_Followed_Where_The_Wheel_Has_Brought_It() => With(
        Page("<div id=\"b\">" + string.Concat(Enumerable.Range(0, 20).Select(static i => $"<a href=\"#to{i}\" style=\"display: block; height: 40px\">link{i}</a>")) + "</div>"), window =>
        {
            Turn(window, -1);
            Turn(window, -1);
            window.Settle();
            Assert.Equal(0, Top(window, "link3") - Top(window, "link4") + 40);
            window.Click(window.PageArea.Left + 10, window.Run("link4").At.Y + 5);
            window.Settle();
            Assert.EndsWith("#to4", window.Address);
        });

    /// <summary>
    /// What the user has selected stays selected when the wheel scrolls the box that it is in, and has come to rest, until
    /// they press somewhere else.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void What_Is_Selected_Stays_Selected()
    {
        string copied = "";
        With(Page(Box), window =>
        {
            BPoint from = window.Run("row2").At, to = window.Run("row3").At;
            window.Drag(new BPoint(from.X + 1, from.Y + 8), new BPoint(to.X + 100, to.Y + 8));
            window.ControlKey("KeyC", 0x43);
            string selected = copied;
            Assert.Contains("row2", selected);

            double row = Top(window, "row4");
            window.Move(window.PageArea.Left + 50, window.PageArea.Top + 50);
            Turn(window, -1);
            window.LetTheWheelRest();
            Assert.Equal(row - 60, Top(window, "row4"));
            copied = "";
            window.ControlKey("KeyC", 0x43);
            Assert.Equal(selected, copied);

            // The menu finds the selection where it is drawn.
            copied = "";
            window.RightClick(from.X + 5, window.Run("row2").At.Y + 8);
            var menu = Assert.IsType<StandardMenu>(window.Session.CapturedElement);
            Assert.True(Assert.Single(menu.Items, static item => item.Id == "copy").IsEnabled);
            Assert.Equal(row - 60, Top(window, "row4"));
            window.Key("Escape", 0x1B);

            window.Click(window.PageArea.Left + 50, window.PageArea.Top + 230);
            window.Settle();
            window.ControlKey("KeyC", 0x43);
            Assert.Equal(("", row - 60), (copied, Top(window, "row4")));
        }, text => copied = text);
    }

    /// <summary>What the pointer is over once the wheel has rested, the page hears without a move of the pointer.</summary>
    [Fact(Timeout = 600000)]
    public void The_Page_Hears_What_Came_Under_The_Pointer() => With(
        Page(Box, script: "document.getElementById('b').addEventListener('mouseover', function (e) { this.nextElementSibling.textContent = 'over ' + e.target.textContent; })"), window =>
        {
            window.Move(window.PageArea.Left + 50, window.PageArea.Top + 50);
            window.Settle();
            Assert.Contains("overrow1", string.Concat(window.Texts().Select(static t => t.Text)));

            Turn(window, -2);
            window.LetTheWheelRest();
            Assert.Contains("overrow4", string.Concat(window.Texts().Select(static t => t.Text)));
        });

    /// <summary>
    /// The checkboxes, radio buttons and drop-downs the window draws itself end where the box ends that they are in: they
    /// were drawn over what is below it, and could be pressed there.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData("<input type=\"checkbox\" id=\"c{0}\" style=\"display: block; margin: 0; width: 20px; height: 20px\">")]
    [InlineData("<input type=\"radio\" name=\"r\" id=\"c{0}\" style=\"display: block; margin: 0; width: 20px; height: 20px\">")]
    [InlineData("<select id=\"c{0}\" style=\"display: block; box-sizing: border-box; width: 80px; height: 20px\"><option>a</option><option>b</option></select>")]
    public void A_Control_In_A_Box_Ends_Where_The_Box_Does(string control) => With(
        Page("<div style=\"height: 100px\">above</div><div id=\"b\">" + string.Concat(Enumerable.Range(0, 12).Select(i =>
            "<div style=\"height: 60px\">" + string.Format(control, i) + "</div>")) + "</div>"), window =>
        {
            // One every 60 pixels, in a box that is 100 to 300 pixels down the page.
            Assert.Equal([100, 160, 220, 280], Shown(window));
            Assert.Null(HostedAt(window, 5, 345));

            Turn(window, -1, y: 150);
            window.Settle();
            Assert.Equal([100, 160, 220, 280], Shown(window));

            // By 10 more, half of one is above the box, where nothing of it can be pressed.
            Turn(window, -1.0 / 6, y: 150);
            window.Settle();
            Assert.Equal([90, 150, 210, 270], Shown(window));
            UiElement first = window.HostedControls.First(static c => c.Visibility == UiVisibility.Visible);
            Assert.Null(HostedAt(window, 5, 95));
            Assert.Same(first, HostedAt(window, 5, 105));

            // By 5 more, it is drawn still, and by 5 more not at all.
            Turn(window, -1.0 / 12, y: 150);
            window.Settle();
            Assert.Equal([85, 145, 205, 265], Shown(window));
            Turn(window, -1.0 / 12, y: 150);
            window.Settle();
            Assert.Equal([140, 200, 260], Shown(window));
        });

    private static double[] Shown(TestWindow window) =>
        [.. window.HostedControls.Where(static c => c.Visibility == UiVisibility.Visible).Select(c => Math.Round(c.Bounds.Top - window.PageArea.Top, 3))];

    private static UiElement? HostedAt(TestWindow window, double x, double y)
    {
        UiElement? hit = window.Session.HitTest(new BPoint(window.PageArea.Left + x, window.PageArea.Top + y));
        return window.HostedControls.FirstOrDefault(c => ReferenceEquals(c, hit));
    }

    /// <summary>The editor over a text field goes with it, and writes into that field and no other.</summary>
    [Fact(Timeout = 600000)]
    public void The_Field_That_Is_Edited_Goes_With_The_Box() => With(
        Page("<div id=\"b\">" + string.Concat(Enumerable.Range(0, 12).Select(i =>
            $"<div style=\"height: 60px\"><input id=\"f{i}\" value=\"field{i}\" style=\"display: block; width: 120px; height: 20px\"></div>")) + "</div>"), window =>
        {
            window.Click(window.PageArea.Left + 60, window.PageArea.Top + 130);
            window.Settle();
            UiElement editor = window.Session.FocusedElement!;
            double top = editor.Bounds.Top;

            Turn(window, -1);
            window.Settle();
            Assert.Equal(top - 60, editor.Bounds.Top);

            window.Type("X");
            window.Settle();
            Assert.Equal(top - 60, editor.Bounds.Top);

            // The next field has the editor now, over its own text.
            window.Key("Tab", 0x09);
            window.Settle();
            Assert.Equal([.. Enumerable.Range(0, 12).Select(static i => i == 2 ? "field2X" : $"field{i}"), "field3"],
                window.Texts().Select(static t => t.Text).Where(static t => t.StartsWith("field", StringComparison.Ordinal)));
        });
}
