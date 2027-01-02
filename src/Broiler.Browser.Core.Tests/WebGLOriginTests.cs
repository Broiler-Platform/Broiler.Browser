using Broiler.Graphics.Color;
using Broiler.Graphics.Imaging;
using Broiler.HtmlBridge;
using static Broiler.Browser.Core.Tests.LoopbackHttpServer;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// WebGL does not let a page read the images of another origin. What is in a texture, a page can read, or find out with a shader,
/// so such an image does not get there, unless its server allows that.
/// </summary>
public class WebGLOriginTests
{
    private const string Page = """
        <!DOCTYPE html><html><body><p id="out">not-run</p>
        <script>
        var gl = document.createElement('canvas').getContext('webgl'), log = [];
        gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
        gl.bindFramebuffer(gl.FRAMEBUFFER, gl.createFramebuffer());
        function drawn(image) {
          var canvas = document.createElement('canvas');
          canvas.width = canvas.height = 2;
          canvas.getContext('2d').drawImage(image, 0, 0);
          return canvas;
        }
        function upload(source) {
          var pixel = new Uint8Array(4);
          gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 2, 2, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
          gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, gl.getParameter(gl.TEXTURE_BINDING_2D), 0);
          var refused = [
            function () { gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, source); },
            function () { gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, gl.RGBA, gl.UNSIGNED_BYTE, source); }
          ].map(function (call) { try { call(); return 'taken'; } catch (e) { return e.name; } });
          gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel);
          return refused.join('+') + '=' + Array.from(pixel).join('.') + '/' + gl.getError();
        }
        var images = [['own', '/image.png'], ['other', 'OTHER/image.png'], ['allowed', 'OTHER/allowed.png', ''], ['forbidden', 'OTHER/image.png', '']], waiting = images.length;
        images.forEach(function (it) {
          var image = new Image();
          if (it.length > 2) image.crossOrigin = it[2];
          image.onload = function () { end(upload(image) + ',' + upload(drawn(image))); };
          image.onerror = function () { end('not-loaded'); };
          image.src = it[1];
          function end(text) {
            log.push(it[0] + ':' + text);
            if (--waiting === 0) document.getElementById('out').textContent = log.sort().join(';');
          }
        });
        </script></body></html>
        """;

    [WebGLFact]
    public void A_Page_Does_Not_Get_The_Images_Of_Another_Origin()
    {
        using var picture = new BBitmap(2, 2);
        picture.Clear(new BColor(9, 8, 7, 255));
        byte[] png = picture.Encode();

        using WebGLCanvasContexts contexts = WebGLSetting.TurnOn();
        using var server = new LoopbackHttpServer();
        server
            .Map("/page", Reply.Text(Page.Replace("OTHER", server.LocalhostUrl(""))))
            .Map("/image.png", new Reply(ContentType: "image/png", Body: png))
            .Map("/allowed.png", new Reply(ContentType: "image/png", Body: png, Headers: [("Access-Control-Allow-Origin", "*")]));
        using var window = new TestWindow(server.Url("/page"), canvasContexts: contexts);
        window.Settle();

        string text = string.Concat(window.Texts().Where(run => window.PageArea.Contains(run.At)).Select(static run => run.Text));
        Assert.Equal(
            [
                "allowed:taken+taken=9.8.7.255/0,taken+taken=9.8.7.255/0",
                "forbidden:not-loaded",
                "other:SecurityError+SecurityError=0.0.0.0/0,SecurityError+SecurityError=0.0.0.0/0",
                "own:taken+taken=9.8.7.255/0,taken+taken=9.8.7.255/0",
            ],
            text.Split(';'));
    }
}
