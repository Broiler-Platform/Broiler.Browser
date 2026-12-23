using System.Net;
using Broiler.Input;
using static Broiler.Browser.Core.Tests.LoopbackHttpServer;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// The wheel scrolls the box or the frame that it is turned over, as the window draws it, and the window's view once that
/// goes no further.
/// </summary>
/// <remarks>
/// It scrolled the view alone, so a list, a chat or a frame that was longer than it is high could not be read to its end.
/// A notch is 60 pixels here. What scrolls was measured in Chromium, with Playwright's <c>page.mouse.wheel</c>.
/// </remarks>
public class WindowWheelTests
{
    // Lines of twenty pixels, so that a line is drawn where its box is scrolled to.
    private static string Lines(string name, int count = 20) =>
        string.Concat(Enumerable.Range(0, count).Select(i => $"<p style=\"margin: 0; height: 20px; font: 16px/20px Arial\">{name}{i}</p>"));

    private static string Box(string name, string style = "", string inner = "") =>
        $"<div id=\"{name}\" style=\"position: absolute; left: 20px; top: 20px; width: 200px; height: 100px; overflow: auto; {style}\">{inner}{Lines(name)}</div>";

    private static string Page(string body, string script = ";", string head = "") =>
        $"<!DOCTYPE html><html><head>{head}</head><body style=\"margin: 0; height: 3000px\">{body}" +
        "<p id=\"below\" style=\"position: absolute; left: 0; top: 300px; margin: 0; font: 16px/20px Arial\">below</p>" +
        $"{(script.Length == 0 ? "" : $"<script>{script}</script>")}</body></html>";

    private static TestWindow Open(LoopbackHttpServer server, string page)
    {
        server.Map("/page", Reply.Text(page));
        var window = new TestWindow(server.Url("/page"));
        window.Settle();
        return window;
    }

    // Turns the wheel down over a point of the page as it is seen, and up by less than nothing.
    private static void Turn(TestWindow window, double x, double y, double notches = 1, bool across = false, InputModifiers modifiers = InputModifiers.None)
    {
        window.Wheel(window.PageArea.Left + x, window.PageArea.Top + y, across ? notches : -notches, across, modifiers);
        window.Settle();
    }

    // Where on the page as it is seen a text is drawn, or the first of some Lines: by any of them, as those that are out of
    // sight need not be.
    private static (int X, int Y) At(TestWindow window, string name)
    {
        var line = 0;
        var at = window.Runs().First(run => run.Run.Text == name || run.Run.Text.StartsWith(name, StringComparison.Ordinal) && int.TryParse(run.Run.Text[name.Length..], out line)).At;
        return ((int)Math.Round(at.X - window.PageArea.Left), (int)Math.Round(at.Y - window.PageArea.Top) - 20 * line);
    }

    /// <summary>A turn over a box moves what is in it and nothing else, and once it is at its end the view.</summary>
    [Fact(Timeout = 600000)]
    public void A_Box_Scrolls_Under_The_Wheel_And_Then_The_View()
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line")));
        var (line, below) = (At(window, "line"), At(window, "below"));

        Turn(window, 100, 60);
        Assert.Equal((line with { Y = line.Y - 60 }, below), (At(window, "line"), At(window, "below")));

        // 300 pixels are all there is, and the rest of the turn is for nothing.
        Turn(window, 100, 60, notches: 5);
        Assert.Equal((line with { Y = line.Y - 300 }, below), (At(window, "line"), At(window, "below")));

        Turn(window, 100, 60);
        Assert.Equal((line.Y - 360, below.Y - 60), (At(window, "line").Y, At(window, "below").Y));

        Turn(window, 600, 60, notches: -1);
        Turn(window, 100, 60, notches: -2);
        Assert.Equal((line.Y - 180, below.Y), (At(window, "line").Y, At(window, "below").Y));
    }

    /// <summary>What is pressed after a turn is what is seen there then.</summary>
    [Fact(Timeout = 600000)]
    public void What_Has_Scrolled_Is_Pressed_Where_It_Is_Seen()
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line"),
            "document.addEventListener('click', function (e) { document.getElementById('below').textContent = 'pressed' + e.target.textContent; });"));

        window.Click(window.PageArea.Left + 100, window.PageArea.Top + 30);
        window.Settle();
        Assert.Contains(window.Texts(), static t => t.Text == "pressedline0");

        Turn(window, 100, 60);
        window.Click(window.PageArea.Left + 100, window.PageArea.Top + 30);
        window.Settle();
        Assert.Contains(window.Texts(), static t => t.Text == "pressedline3");
    }

    /// <summary>The user can press what a turn has brought there before the window has drawn it: the link is followed.</summary>
    [Fact(Timeout = 600000)]
    public void A_Press_Right_After_A_Turn_Lands_On_What_Is_There()
    {
        using var server = new LoopbackHttpServer();
        server.Map("/next", Reply.Text("<!DOCTYPE html><html><body><p>nextpage</p></body></html>"));
        using var window = Open(server, Page(Box("line", inner: "<div style=\"height: 160px\"></div><a href=\"/next\" style=\"display: block; height: 20px; font: 16px/20px Arial\">linktext</a>")));

        window.Wheel(window.PageArea.Left + 100, window.PageArea.Top + 60, -1);
        window.Move(window.PageArea.Left + 31, window.PageArea.Top + 60);
        window.Wheel(window.PageArea.Left + 100, window.PageArea.Top + 60, -1);
        window.Click(window.PageArea.Left + 30, window.PageArea.Top + 20 + 160 - 120 + 10);
        window.Settle();

        Assert.Contains(window.Texts(), static t => t.Text == "nextpage");
    }

    /// <summary>A box in a frame, and a frame in one, scroll from the inside out.</summary>
    [Theory(Timeout = 600000)]
    [InlineData(false)]
    [InlineData(true)]
    public void What_Is_Inside_Scrolls_First(bool isFrame)
    {
        using var server = new LoopbackHttpServer();
        const string size = "display: block; width: 200px; height: 100px; border: 0";
        var inside = isFrame
            ? $"<iframe srcdoc=\"{WebUtility.HtmlEncode($"<!DOCTYPE html><html><body style=\"margin: 0\">{Lines("inner")}</body></html>")}\" style=\"{size}\"></iframe>"
            : $"<div style=\"{size}; overflow: auto\">{Lines("inner")}</div>";
        var framed = WebUtility.HtmlEncode($"<!DOCTYPE html><html><body style=\"margin: 0\">{inside}{Lines("framed")}</body></html>");
        using var window = Open(server,
            Page($"<iframe id=\"f\" srcdoc=\"{framed}\" style=\"position: absolute; left: 20px; top: 20px; width: 300px; height: 200px; border: 0\"></iframe>"));
        var (inner, frame, below) = (At(window, "inner").Y, At(window, "framed").Y, At(window, "below").Y);

        Turn(window, 100, 60, notches: 2);
        Assert.Equal((inner - 120, frame, below), (At(window, "inner").Y, At(window, "framed").Y, At(window, "below").Y));

        // 180 are left of what is inside.
        Turn(window, 100, 60, notches: 5);
        Turn(window, 100, 60);
        Assert.Equal((inner - 360, frame - 60, below), (At(window, "inner").Y, At(window, "framed").Y, At(window, "below").Y));

        Turn(window, 100, 180, notches: 9);
        var end = At(window, "framed").Y;
        Assert.True(end < frame - 200 && At(window, "below").Y == below);

        Turn(window, 100, 180);
        Assert.Equal((end - 60, below - 60), (At(window, "framed").Y, At(window, "below").Y));
    }

    /// <summary>
    /// A frame scrolls as far as its document goes, and one that has nothing to scroll leaves the turn to the view. The layout
    /// had the document of each frame as high as the window, once that had drawn one in quirks mode or was in that itself.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData("<!DOCTYPE html>", 12, 40)]
    [InlineData("<!DOCTYPE html>", 3, 0)]
    [InlineData("", 12, 40)]
    [InlineData("", 3, 0)]
    public void A_Frame_Scrolls_No_Further_Than_Its_Document_Goes(string doctype, int lines, int expected)
    {
        using var server = new LoopbackHttpServer();
        var framed = WebUtility.HtmlEncode($"<!DOCTYPE html><html><body style=\"margin: 0\">{Lines("framed", lines)}</body></html>");
        using var window = Open(server,
            Page($"<iframe srcdoc=\"{framed}\" style=\"position: absolute; left: 20px; top: 20px; width: 300px; height: 200px; border: 0\"></iframe>").Replace("<!DOCTYPE html>", doctype));
        var (frame, below) = (At(window, "framed").Y, At(window, "below").Y);

        if (expected > 0)
        {
            Turn(window, 100, 100);
            Assert.Equal((frame - expected, below), (At(window, "framed").Y, At(window, "below").Y));
        }

        Turn(window, 100, 100);
        Assert.Equal((frame - expected - 60, below - 60), (At(window, "framed").Y, At(window, "below").Y));
    }

    /// <summary>A page needs no script for its boxes to scroll, as long as its markup says that they do.</summary>
    [Theory(Timeout = 600000)]
    [InlineData("overflow: auto", "")]
    [InlineData("overflow-y: scroll", "")]
    [InlineData("", "<style>#line { overflow: hidden auto }</style>")]
    public void A_Page_Without_Scripts_Scrolls_Its_Boxes(string style, string head)
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line").Replace("overflow: auto;", style + ";", StringComparison.Ordinal), script: "", head));
        var (line, below) = (At(window, "line").Y, At(window, "below").Y);

        Turn(window, 100, 60);

        Assert.Equal((line - 60, below), (At(window, "line").Y, At(window, "below").Y));
    }

    /// <summary>
    /// The page's scripts hear the turn before anything scrolls and can keep it all where it is; what they have scheduled
    /// runs without waiting for more input.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void A_Page_Can_Take_The_Turn_For_Itself()
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line"),
            "document.addEventListener('wheel', function (e) { e.preventDefault();" +
            " setTimeout(function () { document.getElementById('below').textContent = 'turned' + e.deltaY + 'by' + e.wheelDelta / -120; }, 100); }, { passive: false });"));
        var (line, below) = (At(window, "line"), At(window, "below"));

        Turn(window, 100, 60, notches: 2);
        Assert.Equal((line, below), (At(window, "line"), At(window, "turned120by2")));

        Turn(window, 600, 60);
        Assert.Equal((line, below), (At(window, "line"), At(window, "turned60by1")));
    }

    /// <summary>A script that goes to another page for a turn is followed at once, and not with the next input.</summary>
    [Fact(Timeout = 600000)]
    public void A_Turn_Can_Take_The_Window_To_Another_Page()
    {
        using var server = new LoopbackHttpServer();
        server.Map("/next", Reply.Text("<!DOCTYPE html><html><body><p>nextpage</p></body></html>"));
        using var window = Open(server, Page(Box("line"), "document.addEventListener('wheel', function () { location.href = '/next'; });"));

        Turn(window, 600, 60);

        Assert.Contains(window.Texts(), static t => t.Text == "nextpage");
    }

    /// <summary>A page that has its overflow hidden stays where it is, and its boxes do not: what is under a dialog of its own.</summary>
    [Fact(Timeout = 600000)]
    public void A_Page_That_Is_Hidden_Is_Not_The_Users_To_Scroll()
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line"), head: "<style>body { overflow: hidden }</style>"));
        var (line, below) = (At(window, "line").Y, At(window, "below").Y);

        Turn(window, 600, 60);
        Turn(window, 100, 60);

        Assert.Equal((line - 60, below), (At(window, "line").Y, At(window, "below").Y));
    }

    /// <summary>A wheel that goes across, and Shift with one that does not, scroll a box across.</summary>
    [Fact(Timeout = 600000)]
    public void A_Box_Scrolls_Across()
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line", inner: "<div style=\"width: 900px; height: 10px\"></div>")));
        var line = At(window, "line");

        Turn(window, 100, 60, across: true);
        Assert.Equal(line with { X = line.X - 60 }, At(window, "line"));

        Turn(window, 100, 60, modifiers: InputModifiers.Shift);
        Assert.Equal(line with { X = line.X - 120 }, At(window, "line"));

        Turn(window, 100, 60, notches: -1, across: true);
        Assert.Equal(line with { X = line.X - 60 }, At(window, "line"));
    }

    /// <summary>With Control nothing scrolls: a browser zooms, which this one does not yet.</summary>
    [Fact(Timeout = 600000)]
    public void Control_Keeps_The_Wheel_From_Scrolling()
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line")));
        var (line, below) = (At(window, "line"), At(window, "below"));

        Turn(window, 100, 60, modifiers: InputModifiers.Control);
        Turn(window, 600, 60, modifiers: InputModifiers.Control);

        Assert.Equal((line, below), (At(window, "line"), At(window, "below")));
    }

    /// <summary>A control that the window draws over the page's is over what that is in, and moves along with it.</summary>
    [Fact(Timeout = 600000)]
    public void A_Turn_Over_A_Hosted_Control_Scrolls_What_It_Is_In()
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line", inner: "<input type=\"checkbox\" style=\"display: block; margin: 60px 0 0; width: 20px; height: 20px\">")));
        var control = Assert.Single(window.HostedControls);
        var (line, top) = (At(window, "line").Y, control.Bounds.Top);

        window.Wheel(control.Bounds.Left + 5, control.Bounds.Top + 5, -0.5);
        window.Settle();

        Assert.Equal((line - 30, top - 30), (At(window, "line").Y, Assert.Single(window.HostedControls).Bounds.Top));
    }

    /// <summary>
    /// Turns that come faster than the window draws are looked up where the page will be drawn: at its end it stays there,
    /// however far they would have gone.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void Turns_Between_Two_Frames_Stay_On_The_Page()
    {
        using var server = new LoopbackHttpServer();
        using var window = Open(server, Page(Box("line", style: "top: 2540px")));
        var seen = 2540 - (3000 - window.PageArea.Height);

        for (var i = 0; i < 100; i++)
            window.Wheel(window.PageArea.Left + 600, window.PageArea.Top + 60, -1);
        window.Wheel(window.PageArea.Left + 100, window.PageArea.Top + seen + 50, -1);
        window.Settle();

        Assert.Equal((int)Math.Round(seen) - 60, At(window, "line").Y);
    }
}
