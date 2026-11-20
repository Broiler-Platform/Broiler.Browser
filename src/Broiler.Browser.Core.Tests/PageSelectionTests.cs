using Broiler.Graphics.Geometry;
using Broiler.UI.Menu.Standard;
using static Broiler.Browser.Core.Tests.LoopbackHttpServer;

namespace Broiler.Browser.Core.Tests;

public sealed class PageSelectionTests
{
    [Fact]
    public void ContextMenuCopiesSelectionAndResolvesLinkAddress()
    {
        using var server = new LoopbackHttpServer();
        server.Map("/page", Reply.Text("""
            <body style="margin:0; font:24px monospace">
            <div style="position:absolute;left:20px;top:20px">
            <a href="/other">Alpha Beta Gamma</a> Delta
            </div>
            </body>
            """));
        string? copied = null;
        using var window = new TestWindow(server.Url("/page"), text => copied = text);
        window.Settle();
        double x = window.PageArea.Left + 25;
        double y = window.PageArea.Top + 30;

        window.RightClick(x, y);
        var menu = Assert.IsType<StandardMenu>(window.Session.CapturedElement);
        Assert.False(Assert.Single(menu.Items, item => item.Id == "copy").IsEnabled);
        Assert.Contains(window.Texts(), run => run.Text == "Copy Link Address");
        ClickMenuItem(window, menu, "Copy Link Address");
        Assert.Equal(server.Url("/other"), copied);
        Assert.Equal(server.Url("/page"), window.Address);

        window.Drag(new BPoint(x - 4, y), new BPoint(x + 118, y));
        window.RightClick(x, y);
        menu = Assert.IsType<StandardMenu>(window.Session.CapturedElement);
        Assert.True(Assert.Single(menu.Items, item => item.Id == "copy").IsEnabled);
        ClickMenuItem(window, menu, "Copy");
        Assert.StartsWith("Alpha Bet", copied);
        Assert.Equal(server.Url("/page"), window.Address);
        Assert.Null(window.Session.CapturedElement);

        window.RightClick(x + 350, y + 50);
        menu = Assert.IsType<StandardMenu>(window.Session.CapturedElement);
        Assert.Equal(new[] { "copy", "selectAll" }, menu.Items.Select(item => item.Id));
        Assert.False(menu.Items[0].IsEnabled);
        ClickMenuItem(window, menu, "Select All");
        window.ControlKey("KeyC", 0x43);
        Assert.Equal("Alpha Beta Gamma Delta", copied);
    }

    [Fact]
    public void PageCanCancelItsContextMenu()
    {
        using var server = new LoopbackHttpServer();
        server.Map("/page", Reply.Text("""
            <body style="margin:0">
            <div style="position:absolute;left:20px;top:20px" id="target">Right click here</div>
            <script>
            document.getElementById('target').addEventListener('contextmenu', event => {
                if (event.button === 2) {
                    event.preventDefault();
                    document.getElementById('target').textContent = 'Handled by page';
                }
            });
            </script>
            </body>
            """));
        using var window = new TestWindow(server.Url("/page"));
        window.Settle();

        window.RightClick(window.PageArea.Left + 25, window.PageArea.Top + 28);

        Assert.Null(window.Session.CapturedElement);
        Assert.Contains(window.Texts(), run => run.Text.Contains("Handled", StringComparison.Ordinal));
    }

    private static void ClickMenuItem(TestWindow window, StandardMenu menu, string text)
    {
        BRect bounds = Assert.Single(menu.GetSemanticNode().Children, item => item.Name == text).Bounds;
        window.Click(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
    }

    [Fact]
    public void DragAndSelectAllCopyRenderedTextWithoutFollowingTheLink()
    {
        using var server = new LoopbackHttpServer();
        server.Map("/page", Reply.Text("""
            <body style="margin:0; font:24px monospace">
            <div style="position:absolute;left:20px;top:20px">
            <a href="/other" onclick="document.body.dataset.clicked = true">Alpha Beta Gamma</a> Delta
            </div>
            </body>
            """));
        string copied = "previous clipboard";
        using var window = new TestWindow(server.Url("/page"), text => copied = text);
        window.Settle();

        var origin = new BPoint(window.PageArea.Left + 20, window.PageArea.Top + 30);
        window.Drag(new BPoint(origin.X + 1, origin.Y), new BPoint(origin.X + 123, origin.Y));
        window.ControlKey("KeyC", 0x43);
        Assert.StartsWith("Alpha Bet", copied);
        Assert.DoesNotContain("Delta", copied);
        Assert.Equal(server.Url("/page"), window.Address);
        Assert.Null(window.Session.CapturedElement);

        window.ControlKey("KeyA", 0x41);
        window.ControlKey("KeyC", 0x43);
        Assert.Equal("Alpha Beta Gamma Delta", copied);
    }
}
