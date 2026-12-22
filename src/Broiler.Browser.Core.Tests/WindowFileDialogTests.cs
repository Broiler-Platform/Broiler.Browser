using Broiler.UI.Button.Standard;
using Broiler.UI.FileDialog.Standard;
using static Broiler.Browser.Core.Tests.LoopbackHttpServer;

namespace Broiler.Browser.Core.Tests;

/// <summary>
/// The window opens its file dialog when the page asks for it: for a click on the label of a file input, for a
/// script's click on one in answer to the user's, and for the control the window draws over one -- once, and for
/// an input it draws nothing for as well.
/// </summary>
/// <remarks>
/// The dialog opened for the control alone. A page that hides its file input behind a label or a button of its own,
/// as most do, could not be given a file. What the page asks for and when was measured in Chromium
/// (Broiler.HtmlBridge, <c>FilePickRequestTests</c>).
/// </remarks>
public sealed class WindowFileDialogTests : IDisposable
{
    private const string Upload = "position: absolute; left: 0; top: 40px; width: 120px; height: 30px; display: block";
    private const string Second = "position: absolute; left: 200px; top: 40px; width: 120px; height: 30px; display: block";

    /// <summary>Writes what an input hears of the user's choice, and the files it then has, into the page.</summary>
    private const string Listen =
        "var out = document.getElementById('out'), log = [];" +
        "function note(t) { log.push(t); out.textContent = 'file' + 'marker ' + log.join(' '); }" +
        "function listen(input) { ['input', 'change', 'cancel'].forEach(function (type) { input.addEventListener(type, function () {" +
        " note(type + '=' + Array.from(input.files).map(function (f) { return f.name; }).join('+')); }); }); }";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("broiler-dialog-");
    private readonly List<HtmlFilePickEventArgs> _asked = [];

    public void Dispose() => _folder.Delete(recursive: true);

    private string FileNamed(string name)
    {
        string path = Path.Combine(_folder.FullName, name);
        File.WriteAllText(path, "bytes of " + name);
        return path;
    }

    /// <summary>Shows <paramref name="body"/>, with its dialogs answered by <paramref name="choose"/> in turn.</summary>
    private TestWindow Open(LoopbackHttpServer server, string body, params string?[] choose)
    {
        server.Map("/page", Reply.Text(
            $"<!DOCTYPE html><html><body style=\"margin: 0\"><p id=\"out\" style=\"position: absolute; left: 0; top: 0; margin: 0\"></p>{body}</body></html>"));
        var window = new TestWindow(server.Url("/page"));
        window.Settle();
        window.ChooseFile = pick =>
        {
            _asked.Add(pick);
            return choose[_asked.Count - 1];
        };
        return window;
    }

    private static void ClickPage(TestWindow window, double x, double y)
    {
        window.Click(window.PageArea.Left + x, window.PageArea.Top + y);
        window.Settle();
    }

    private static string Painted(TestWindow window) => string.Join(" ", window.Texts().Select(static t => t.Text));

    /// <summary>
    /// A click on the label of an input that is not displayed opens the dialog once. The file is the page's, with
    /// <c>input</c> and <c>change</c>, and the form's submission sends it -- also of an input with no id, which
    /// has no control to be found by.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData("<label for=\"up\" style=\"" + Upload + "\">Upload</label><input type=\"file\" id=\"up\" name=\"doc\" style=\"display:none\">")]
    [InlineData("<label style=\"" + Upload + "\">Upload<input type=\"file\" name=\"doc\" style=\"display:none\"></label>")]
    public void A_Click_On_The_Label_Of_A_Hidden_Input_Opens_The_Dialog(string upload)
    {
        using var server = new LoopbackHttpServer();
        server.Map("/sent", Reply.Text("<!DOCTYPE html><html><body><p>sentmarker</p></body></html>"));
        using TestWindow window = Open(server,
            $"<input type=\"file\" style=\"display:none\"><form action=\"/sent\" method=\"post\" enctype=\"multipart/form-data\">{upload}<button style=\"{Second}\">Send</button></form>" +
            $"<script>{Listen}listen(document.getElementsByName('doc')[0]);</script>",
            FileNamed("a.txt"));

        ClickPage(window, 20, 55);

        Assert.Equal(1, Assert.Single(_asked).FileInputIndex);
        Assert.Contains("filemarker input=a.txt change=a.txt", Painted(window));

        ClickPage(window, 220, 55);
        string posted = Assert.Single(server.RequestsFor("/sent")).Body;
        Assert.Contains("name=\"doc\"; filename=\"a.txt\"", posted, StringComparison.Ordinal);
        Assert.Contains("bytes of a.txt", posted, StringComparison.Ordinal);
    }

    /// <summary>The same on a page with no script and no form, whose scripts did not run at all: a label is its page's to act on.</summary>
    [Fact(Timeout = 600000)]
    public void A_Page_Without_Scripts_Has_Its_Labels_Too()
    {
        using var server = new LoopbackHttpServer();
        using TestWindow window = Open(server,
            $"<label for=\"f\" style=\"{Upload}\">Upload</label><input type=\"file\" id=\"f\" style=\"display:none\">",
            FileNamed("a.txt"));

        ClickPage(window, 20, 55);

        Assert.Equal("f", Assert.Single(_asked).ControlId);
    }

    /// <summary>
    /// A script's <c>click()</c> on an input opens the dialog in answer to the user's click, there and from a
    /// timer after it, and does nothing as the page loads. A dialog closed without a file is the input's
    /// <c>cancel</c>.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData("f.click();")]
    [InlineData("setTimeout(function () { f.click(); }, 200);")]
    [InlineData("f.showPicker();")]
    public void A_Scripts_Click_Opens_The_Dialog_After_The_Users(string answer)
    {
        using var server = new LoopbackHttpServer();
        using TestWindow window = Open(server,
            $"<button id=\"b\" style=\"{Upload}\">Upload</button><input type=\"file\" id=\"f\" style=\"display:none\"><script>{Listen}" +
            "var f = document.getElementById('f'); listen(f); f.click();" +
            $"document.getElementById('b').addEventListener('click', function () {{ {answer} }});</script>",
            null, FileNamed("a.txt"));
        Assert.Empty(_asked);

        ClickPage(window, 20, 55);
        Assert.Single(_asked);
        Assert.Contains("filemarker cancel=", Painted(window));

        ClickPage(window, 20, 55);
        Assert.Equal(2, _asked.Count);
        Assert.Contains("filemarker cancel= input=a.txt change=a.txt", Painted(window));
    }

    /// <summary>
    /// The control the window draws over an input opens the dialog once: the page asks for it, and the control
    /// does not as well. By a key too, and not for a click the page cancelled.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void The_Inputs_Own_Control_Opens_The_Dialog_Once()
    {
        using var server = new LoopbackHttpServer();
        using TestWindow window = Open(server,
            $"<input type=\"file\" id=\"f\" style=\"{Upload}\"><input type=\"file\" id=\"g\" style=\"{Second}\"><script>" +
            "document.getElementById('g').addEventListener('click', function (e) { e.preventDefault(); });</script>",
            FileNamed("a.txt"), null, null);

        ClickPage(window, 20, 55);
        Assert.Equal("f", Assert.Single(_asked).ControlId);
        Assert.Equal(["a.txt", "Choose File"], window.HostedControls.Cast<StandardButton>().Select(static control => control.Text));

        window.Key("Enter", 0x0D);
        Assert.Equal(2, _asked.Count);
        window.Key("Space", 0x20, " ");
        Assert.Equal(3, _asked.Count);

        ClickPage(window, 220, 55);
        Assert.Equal(3, _asked.Count);
    }

    /// <summary>
    /// A tap opens the dialog as a click does: on the label of an input that is not displayed, and on the control
    /// the window draws over one, which is the only one to get it. The page hears that one's click too, and can
    /// cancel it.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData("<label for=\"f\" style=\"" + Upload + "\">Upload</label><input type=\"file\" id=\"f\" style=\"display:none\">", "", "click change=a.txt")]
    [InlineData("<input type=\"file\" id=\"f\" style=\"" + Upload + "\">", "", "click change=a.txt")]
    [InlineData("<input type=\"file\" id=\"f\" style=\"" + Upload + "\">", "e.preventDefault();", "click")]
    public void A_Tap_Opens_The_Dialog(string upload, string onClick, string heard)
    {
        using var server = new LoopbackHttpServer();
        using TestWindow window = Open(server,
            $"{upload}<script>{Listen}var f = document.getElementById('f');" +
            $"f.addEventListener('click', function (e) {{ note('click'); {onClick} }});" +
            "f.addEventListener('change', function () { note('change=' + f.files[0].name); });</script>",
            FileNamed("a.txt"));

        window.Tap(window.PageArea.Left + 20, window.PageArea.Top + 55);
        window.Settle();

        Assert.Equal(onClick.Length == 0 ? 1 : 0, _asked.Count);
        Assert.Contains("filemarker " + heard + " ", Painted(window) + " ");
    }

    /// <summary>An input a script made and never put in the page, or took out again, gets its file.</summary>
    [Theory(Timeout = 600000)]
    [InlineData("i.click();")]
    [InlineData("document.body.appendChild(i); i.click(); i.remove();")]
    public void An_Input_That_Is_Not_In_The_Page_Gets_Its_File(string click)
    {
        using var server = new LoopbackHttpServer();
        using TestWindow window = Open(server,
            $"<button id=\"b\" style=\"{Upload}\">Upload</button><input type=\"file\" id=\"other\" style=\"{Second}\"><script>{Listen}" +
            "document.getElementById('b').addEventListener('click', function () { var i = document.createElement('input'); i.type = 'file'; i.accept = '.txt';" +
            $" listen(i); {click} }});</script>",
            FileNamed("a.txt"));

        ClickPage(window, 20, 55);

        Assert.Equal(".txt", Assert.Single(_asked).Accept);
        Assert.Contains("filemarker input=a.txt change=a.txt", Painted(window));
        Assert.Equal("Choose File", Assert.IsType<StandardButton>(Assert.Single(window.HostedControls)).Text);
    }

    /// <summary>
    /// The dialog gives one file at a time, so an input that takes several keeps those it has. One the page has
    /// emptied since, as an upload widget does with every choice it has read, has none to keep: it was given
    /// the earlier files again.
    /// </summary>
    [Theory(Timeout = 600000)]
    [InlineData("", "change=a.txt change=a.txt+b.txt")]
    [InlineData("f.value = '';", "change=a.txt change=b.txt")]
    public void An_Input_That_Takes_Several_Files_Keeps_What_The_Page_Left_It(string onChange, string heard)
    {
        using var server = new LoopbackHttpServer();
        using TestWindow window = Open(server,
            $"<label for=\"f\" style=\"{Upload}\">Upload</label><input type=\"file\" id=\"f\" multiple style=\"display:none\"><script>{Listen}" +
            "var f = document.getElementById('f'); f.addEventListener('change', function () {" +
            $" note('change=' + Array.from(f.files).map(function (file) {{ return file.name; }}).join('+')); {onChange} }});</script>",
            FileNamed("a.txt"), FileNamed("b.txt"));

        ClickPage(window, 20, 55);
        ClickPage(window, 20, 55);

        Assert.Contains("filemarker " + heard, Painted(window));
    }

    /// <summary>A page that submits its form when a file is chosen, with no button to press, uploads it at once.</summary>
    [Fact(Timeout = 600000)]
    public void A_Form_Submitted_On_Change_Is_Sent()
    {
        using var server = new LoopbackHttpServer();
        server.Map("/sent", Reply.Text("<!DOCTYPE html><html><body><p>sentmarker</p></body></html>"));
        using TestWindow window = Open(server,
            "<form action=\"/sent\" method=\"post\" enctype=\"multipart/form-data\">" +
            $"<label for=\"f\" style=\"{Upload}\">Upload</label><input type=\"file\" id=\"f\" name=\"f\" onchange=\"this.form.submit()\" style=\"display:none\"></form>",
            FileNamed("a.txt"));

        ClickPage(window, 20, 55);

        Assert.Contains("sentmarker", Painted(window));
        Assert.Contains("bytes of a.txt", Assert.Single(server.RequestsFor("/sent")).Body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The dialog itself: one is on screen, it lists what the input accepts first and everything on demand, and
    /// what it is closed with reaches the page.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void The_Dialog_Lists_What_The_Input_Accepts_And_Its_Answer_Reaches_The_Page()
    {
        using var server = new LoopbackHttpServer();
        using TestWindow window = Open(server,
            $"<label for=\"f\" style=\"{Upload}\">Upload</label><input type=\"file\" id=\"f\" accept=\"image/png, .PDF\" style=\"display:none\"><script>{Listen}listen(document.getElementById('f'));</script>");
        window.ChooseFile = null;

        ClickPage(window, 20, 55);
        var dialog = Assert.IsType<StandardFileDialog>(window.Session.ModalElement);
        Assert.Equal(["*.png;*.pdf", "*.*"], dialog.FileTypeFilters.Select(static filter => filter.Pattern));
        Assert.Equal("*.png;*.pdf", dialog.SelectedFileTypeFilter?.Pattern);

        Assert.True(dialog.Cancel());
        window.Settle();
        Assert.Null(window.Session.ModalElement);
        Assert.Contains("filemarker cancel=", Painted(window));

        ClickPage(window, 20, 55);
        Assert.True(Assert.IsType<StandardFileDialog>(window.Session.ModalElement).Accept(FileNamed("a.pdf")));
        window.Settle();
        Assert.Null(window.Session.ModalElement);
        Assert.Contains("filemarker cancel= input=a.pdf change=a.pdf", Painted(window));
    }

    /// <summary>
    /// A page that is left while its dialog is open takes the dialog with it. The next page has an input in the
    /// same place, which was given the file the user chose for the one before.
    /// </summary>
    [Fact(Timeout = 600000)]
    public void The_Dialog_Closes_With_Its_Page()
    {
        using var server = new LoopbackHttpServer();
        server.Map("/next", Reply.Text(
            $"<!DOCTYPE html><html><body><p id=\"out\">nextmarker</p><input type=\"file\" id=\"f\"><script>{Listen}listen(document.getElementById('f'));</script></body></html>"));
        using TestWindow window = Open(server,
            $"<label for=\"f\" style=\"{Upload}\">Upload</label><input type=\"file\" id=\"f\" style=\"display:none\"><script>" +
            "document.getElementById('f').addEventListener('click', function () { setTimeout(function () { location.href = '/next'; }, 100); });</script>");
        window.ChooseFile = null;

        window.Click(window.PageArea.Left + 20, window.PageArea.Top + 55);
        var dialog = Assert.IsType<StandardFileDialog>(window.Session.ModalElement);
        window.Settle();

        Assert.True(dialog.IsResultCompleted);
        Assert.Null(window.Session.ModalElement);
        Assert.Contains("nextmarker", Painted(window));
        Assert.DoesNotContain("filemarker", Painted(window));
    }

    /// <summary>What an <c>accept</c> becomes in the dialog: nothing when it names a type no extension is known for.</summary>
    [Theory]
    [InlineData("", null)]
    [InlineData(" , nonsense", null)]
    [InlineData(".CSV,.tar.gz", "*.csv;*.tar.gz")]
    [InlineData("image/jpeg, .jpg", "*.jpg;*.jpeg")]
    [InlineData("AUDIO/*", "*.mp3;*.wav;*.ogg")]
    [InlineData("image/png,application/x-unheard-of", null)]
    public void An_Accept_Names_The_Dialogs_Patterns(string accept, string? patterns) =>
        Assert.Equal(patterns, PageFiles.PatternsFor(accept));
}
