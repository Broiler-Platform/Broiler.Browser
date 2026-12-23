using System.Drawing;
using Broiler.HTML.Image;

namespace Broiler.Browser.Core.Tests;

/// <summary>What the window takes to be in view of an element, for the ways the boxes around it cut it off and draw it.</summary>
public class DrawnBoxTests
{
    /// <summary>
    /// Each case is a checkbox of 20 by 20 pixels and a box that is 60 by 60 inside its border, from 102,102 to
    /// 162,162. Expected is what Chromium 159 shows of the checkbox for the same page, measured with an
    /// <c>IntersectionObserver</c>: the x, y, width and height of its <c>intersectionRect</c>, all 0 when it shows none.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData("overflow: auto", 102, 152, 20, 10,
        """<div class="box" style="overflow: auto"><p></p><input type="checkbox"></div>""")]
    [InlineData("overflow: scroll", 102, 152, 20, 10,
        """<div class="box" style="overflow: scroll"><p></p><input type="checkbox"></div>""")]
    [InlineData("overflow: hidden", 102, 152, 20, 10,
        """<div class="box" style="overflow: hidden"><p></p><input type="checkbox"></div>""")]
    [InlineData("overflow: clip", 102, 152, 20, 10,
        """<div class="box" style="overflow: clip"><p></p><input type="checkbox"></div>""")]
    [InlineData("overflow: clip with a margin", 102, 152, 20, 14,
        """<div class="box" style="overflow: clip; overflow-clip-margin: 4px"><p></p><input type="checkbox"></div>""")]
    [InlineData("overflow: hidden, which no margin applies to", 102, 152, 20, 10,
        """<div class="box" style="overflow: hidden; overflow-clip-margin: 4px"><p></p><input type="checkbox"></div>""")]
    [InlineData("overflow of two keywords", 102, 152, 20, 10,
        """<div class="box" style="overflow: hidden auto"><p></p><input type="checkbox"></div>""")]
    [InlineData("overflow: visible", 102, 152, 20, 20,
        """<div class="box" style="overflow: visible"><p></p><input type="checkbox"></div>""")]
    [InlineData("contain: paint", 102, 152, 20, 10,
        """<div class="box" style="contain: paint"><p></p><input type="checkbox"></div>""")]
    [InlineData("contain: content", 102, 152, 20, 10,
        """<div class="box" style="contain: content"><p></p><input type="checkbox"></div>""")]
    [InlineData("contain: layout", 102, 152, 20, 20,
        """<div class="box" style="contain: layout"><p></p><input type="checkbox"></div>""")]
    [InlineData("a hidden box around a visible control", 102, 152, 20, 10,
        """<div class="box" style="overflow: auto; visibility: hidden"><p></p><input type="checkbox" style="visibility: visible"></div>""")]
    [InlineData("an inline box, which overflow does not apply to", 102, 152, 20, 20,
        """<div class="box"><span style="overflow: hidden"><p></p><input type="checkbox"></span></div>""")]
    [InlineData("a table row, which overflow does not apply to", 102, 152, 20, 20,
        """<table class="box" style="border-spacing: 0"><tr style="overflow: hidden"><td style="padding: 0; vertical-align: top"><div style="height: 40px"><p></p><input type="checkbox"></div></td></tr></table>""")]
    [InlineData("the body, whose overflow is the window's", 0, 50, 20, 20,
        """<style>body { overflow: hidden; height: 60px }</style><p></p><input type="checkbox">""")]
    [InlineData("a box in a box, both cutting it off", 102, 152, 15, 10,
        """<div class="box" style="overflow: hidden"><div style="margin-top: 45px; width: 15px; height: 60px; overflow: auto"><div style="height: 5px"></div><input type="checkbox"></div></div>""")]
    [InlineData("a box out of view in a box", 0, 0, 0, 0,
        """<div class="box" style="overflow: hidden"><p></p><p></p><div style="overflow: auto; height: 30px"><input type="checkbox"></div></div>""")]
    [InlineData("relative", 102, 152, 20, 10,
        """<div class="flat" style="overflow: auto"><input type="checkbox" style="position: relative; top: 50px"></div>""")]
    [InlineData("absolute, placed in the box", 102, 152, 20, 10,
        """<div class="flat" style="overflow: auto; position: relative"><input type="checkbox" style="position: absolute; top: 50px"></div>""")]
    [InlineData("absolute, placed in something around the box", 102, 152, 20, 20,
        """<div class="flat" style="overflow: auto"><input type="checkbox" style="position: absolute; left: 102px; top: 152px"></div>""")]
    [InlineData("absolute, placed between two boxes", 102, 152, 20, 10,
        """<div class="flat" style="overflow: hidden"><div style="position: relative; margin-top: 30px"><div style="overflow: hidden; height: 5px"><input type="checkbox" style="position: absolute; top: 20px"></div></div></div>""")]
    [InlineData("fixed", 102, 152, 20, 20,
        """<div class="box" style="overflow: auto"><input type="checkbox" style="position: fixed; left: 102px; top: 152px"></div>""")]
    [InlineData("fixed, in a transformed box", 102, 152, 20, 10,
        """<div class="box" style="overflow: auto; transform: translate(0, 0)"><input type="checkbox" style="position: fixed; left: 0; top: 50px"></div>""")]
    [InlineData("fixed, in a box that contains its paint", 102, 152, 20, 10,
        """<div class="box" style="contain: paint"><input type="checkbox" style="position: fixed; left: 0; top: 50px"></div>""")]
    [InlineData("in the top layer", 102, 152, 20, 20,
        """<div class="box" style="overflow: hidden"><div popover="manual" data-broiler-top-layer="1" style="display: block; position: fixed; inset: 152px auto auto 102px; margin: 0; border: 0; padding: 0"><input type="checkbox"></div></div>""")]
    [InlineData("slid into view", 102, 122, 20, 20,
        """<div class="box" style="overflow: hidden"><div style="transform: translateY(-30px)"><p></p><input type="checkbox"></div></div>""")]
    [InlineData("slid out of view in part", 102, 102, 20, 10,
        """<div class="box" style="overflow: hidden"><div style="transform: translateY(-60px)"><p></p><input type="checkbox"></div></div>""")]
    [InlineData("slid out of view", 0, 0, 0, 0,
        """<div class="box" style="overflow: hidden"><div style="transform: translateX(-100%)"><p></p><input type="checkbox"></div></div>""")]
    [InlineData("centered by a transform", 70, 120, 20, 10,
        """<div class="box" style="overflow: auto; transform: translate(-50%, -50%)"><p></p><input type="checkbox"></div>""")]
    [InlineData("drawn at half its size", 101, 126, 10, 5,
        """<div class="box" style="overflow: auto; transform: scale(0.5); transform-origin: 0 0"><p></p><input type="checkbox"></div>""")]
    public void What_Is_In_View_Is_What_Chromium_Shows(string what, float x, float y, float width, float height, string markup)
    {
        RectangleF expected = new(x, y, width, height);
        RectangleF actual = Checkbox(markup).InView;

        Assert.True(
            expected.IsEmpty ? actual.IsEmpty : RectangleF.Inflate(expected, 0.01f, 0.01f).Contains(actual) && RectangleF.Inflate(actual, 0.01f, 0.01f).Contains(expected),
            $"{what}: Chromium shows {expected}, the window {actual}");
    }

    /// <summary>
    /// Of a transform that the layout does not resolve, nothing says where it draws what is in it. A box around it cuts
    /// none of that off then, for it could be in view: Chromium shows this one at 102,122.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void Nothing_Is_Cut_Off_Across_A_Transform_That_Is_Not_Resolved()
    {
        DrawnBox checkbox = Checkbox(
            """<div class="box" style="overflow: hidden"><div style="transform: translate3d(0, -30px, 0)"><p></p><input type="checkbox"></div></div>""");

        Assert.Null(checkbox.Clip);
        Assert.Equal(new RectangleF(102, 152, 20, 20), checkbox.InView);
    }

    private static DrawnBox Checkbox(string markup)
    {
        using HtmlContainer page = new()
        {
            AvoidAsyncImagesLoading = true,
            AvoidImagesLateLoading = true,
            PlacesAnchoredBoxes = true,
            MaxSize = new SizeF(800, 600),
        };
        page.SetHtmlWithStyleSet($$"""
            <!DOCTYPE html><html><head><style>
            body { margin: 0 }
            .box { position: absolute; left: 100px; top: 100px; width: 60px; height: 60px; border: 2px solid }
            .flat { margin: 100px; width: 60px; height: 60px; border: 2px solid }
            p { height: 50px; margin: 0 }
            input { display: block; width: 20px; height: 20px; margin: 0 }
            </style></head><body>{{markup}}</body></html>
            """);
        page.PerformLayout(new RectangleF(0, 0, 800, 600));
        return Assert.Single(DrawnBox.Find(page.LatestFragmentTree, static fragment => fragment.Style.TagName == "input"));
    }
}
