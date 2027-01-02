using System.Collections.Concurrent;
using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Imaging;
using Broiler.Graphics.RenderList;
using Broiler.Graphics.Rendering;
using Broiler.Graphics.Text;
using Broiler.HtmlBridge;
using Broiler.Input;
using Broiler.Input.Keyboard;
using Broiler.Input.Mouse;
using Broiler.Input.Text;
using Broiler.UI;

namespace Broiler.Browser.Core.Tests;

/// <summary>A whole browser over a headless host, 800×600, run until its page is done.</summary>
internal sealed class TestWindow : IDisposable
{
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly BrowserUiHost _host;
    private readonly BImageRenderer _renderer = new();
    private readonly BrowserProfile _profile;
    private readonly BrowserApp _app;
    private BRenderList? _frame;
    private bool _tickArmed;
    private long _sequence;

    public TestWindow(string url, Action<string>? copyText = null, ICanvasContextProvider? canvasContexts = null)
    {
        _host = new BrowserUiHost(
            static () => new BSize(800, 600),
            static () => 1.0,
            static () => { },
            _ => Presenting?.Invoke(),
            action => { _posted.Enqueue(action); return true; },
            setClipboardText: copyText);
        _profile = BrowserProfile.CreateEphemeral();
        _app = new BrowserApp(_host, () => _renderer, url, active => _tickArmed = active, _profile, canvasContexts: canvasContexts);
    }

    /// <summary>Runs the page until it has nothing left to do, and the status line says <paramref name="status"/>.</summary>
    public void Settle(string status = "Done")
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddMinutes(2);
        while (DateTimeOffset.UtcNow < deadline)
        {
            while (_posted.TryDequeue(out Action? action))
                action();

            // A window's animation tick, once armed, fires at least once.
            if (_app.HasPendingWork || _tickArmed)
            {
                _tickArmed = false;
                _app.StepAnimation();
            }

            if (_host.IsInvalidated)
                _frame = _app.RenderFrame();

            if (string.Equals(_app.Status, status, StringComparison.Ordinal) && _posted.IsEmpty && !_host.IsInvalidated
                && !_tickArmed)
            {
                break;
            }

            Thread.Sleep(5);
        }

        Assert.Equal(status, _app.Status);
        _frame = _app.RenderFrame();
    }

    /// <summary>Where the page is drawn in the window.</summary>
    public BRect PageArea => _app.PageArea;

    /// <summary>The controls the window draws over the page's own.</summary>
    public IReadOnlyList<UiElement> HostedControls => _app.HostedControls;

    /// <summary>Answers the window's file dialog in its place: the path chosen, or null for a cancelled one.</summary>
    public Func<HtmlFilePickEventArgs, string?>? ChooseFile
    {
        set => _app.ChooseFile = value;
    }

    /// <summary>The address the window shows.</summary>
    public string Address => _app.AddressText;

    /// <summary>The window's back button: false when there is nothing to go back to.</summary>
    public bool GoBack() => _app.TryGoBack();

    /// <summary>Every text run of the last frame, with where it was drawn in the window.</summary>
    public IReadOnlyList<(string Text, BPoint At)> Texts() =>
        [.. Runs().Select(static run => (run.Run.Text, run.At))];

    /// <summary>The first text run of the last frame that contains <paramref name="marker"/>, and where it was drawn.</summary>
    public (BTextRun Run, BPoint At) Run(string marker)
    {
        foreach (var run in Runs())
        {
            if (run.Run.Text.Contains(marker, StringComparison.Ordinal))
                return run;
        }

        Assert.Fail($"'{marker}' was not painted. Painted: {string.Join(" | ", Texts().Select(static t => $"{t.Text}@{t.At.X:0},{t.At.Y:0}"))}");
        return default;
    }

    /// <summary>Every text run of the last frame, as drawn, with where it was drawn in the window.</summary>
    public IReadOnlyList<(BTextRun Run, BPoint At)> Runs()
    {
        var texts = new List<(BTextRun, BPoint)>();
        var transforms = new Stack<BMatrix3x2>();
        var current = BMatrix3x2.Identity;
        foreach (var command in _frame?.Commands ?? [])
        {
            switch (command)
            {
                case BRenderCommand.PushTransform push:
                    transforms.Push(current);
                    current = push.Transform * current;
                    break;
                case BRenderCommand.PopTransform when transforms.Count > 0:
                    current = transforms.Pop();
                    break;
                case BRenderCommand.DrawText text:
                    texts.Add((text.Text, current.Transform(text.Origin)));
                    break;
            }
        }

        return texts;
    }

    /// <summary>
    /// Every command of the last frame in the order it was drawn, a filled rectangle as its rectangle in the window
    /// and its colour, a text run as its text: what paint order and a backdrop are read from.
    /// </summary>
    public List<(string? Text, BRect Rect, Broiler.Graphics.Color.BColor Color)> Painting()
    {
        var painting = new List<(string?, BRect, Broiler.Graphics.Color.BColor)>();
        var transforms = new Stack<BMatrix3x2>();
        var current = BMatrix3x2.Identity;
        foreach (var command in _frame?.Commands ?? [])
        {
            switch (command)
            {
                case BRenderCommand.PushTransform push:
                    transforms.Push(current);
                    current = push.Transform * current;
                    break;
                case BRenderCommand.PopTransform when transforms.Count > 0:
                    current = transforms.Pop();
                    break;
                case BRenderCommand.FillRect fill:
                    var topLeft = current.Transform(new BPoint(fill.Rect.Left, fill.Rect.Top));
                    var bottomRight = current.Transform(new BPoint(fill.Rect.Right, fill.Rect.Bottom));
                    painting.Add((null, new BRect(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y), fill.Color));
                    break;
                case BRenderCommand.DrawText text:
                    var at = current.Transform(text.Origin);
                    painting.Add((text.Text.Text, new BRect(at.X, at.Y, 0, 0), default));
                    break;
            }
        }

        return painting;
    }

    /// <summary>The last frame as the user sees it, with all that is cut off and all that lies over something else.</summary>
    public BBitmap Picture() =>
        _renderer.RenderToImage(_frame!, new BSurfaceDescriptor(new BSize(800, 600), 1.0), new BFrameContext(BColor.White));

    /// <summary>Whether <paramref name="marker"/> was drawn inside the 600px-tall window.</summary>
    public bool IsInView(string marker) =>
        Texts().Any(t => t.Text.Contains(marker, StringComparison.Ordinal) && t.At.Y >= 0 && t.At.Y < 600);

    public string Describe() =>
        string.Join("; ", Texts().Where(static t => t.Text.Contains("marker", StringComparison.Ordinal)).Select(static t => $"{t.Text}@{t.At.Y:0}"));

    /// <summary>Moves the pointer to (<paramref name="x"/>, <paramref name="y"/>) in the window, with no button held.</summary>
    public void Move(double x, double y) =>
        _app.Dispatch(UiInputEvent.FromMouseMove(new MouseMoveEvent(
            new InputEventHeader(
                InputDeviceId.FromOpaqueValue("test-pointer"),
                new InputTimestamp(++_sequence, TimeSpan.TicksPerSecond, "test"),
                _sequence),
            InputPoint.ClientDeviceIndependentPixels(x, y),
            MouseButtons.None,
            InputEventSource.Synthetic)));

    /// <summary>
    /// Presses and releases the key the keyboard layer names <paramref name="name"/> (<c>KeyA</c>,
    /// <c>Enter</c>, <c>Tab</c>), whose Windows virtual-key code is <paramref name="virtualKey"/>,
    /// typing <paramref name="text"/> in between when the key types something.
    /// </summary>
    public void Key(string name, int virtualKey, string? text = null, bool shift = false)
    {
        KeyboardModifierState modifiers = shift ? KeyboardModifierState.Shift | KeyboardModifierState.LeftShift : KeyboardModifierState.None;
        _app.Dispatch(KeyEvent(name, virtualKey, KeyboardKeyTransition.Down, modifiers));
        if (text is not null)
            _app.Dispatch(UiInputEvent.FromKeyboardText(new KeyboardTextEvent(NextHeader("test-keyboard"), text)));
        _app.Dispatch(KeyEvent(name, virtualKey, KeyboardKeyTransition.Up, modifiers));
    }

    /// <summary>The window's print host: what Ctrl+P prints through.</summary>
    public IUiPrintHost? PrintHost
    {
        set => _app.PrintHost = value;
    }

    /// <summary>The window's UI session, to find the print dialog Ctrl+P opens.</summary>
    public UiSession Session => _app.Session;

    /// <summary>True while a print dialog is open or its job is being handed over.</summary>
    public bool IsPrinting => _app.IsPrinting;

    /// <summary>Called with each frame that is drawn, just before the window is told that it is.</summary>
    public Action? Presenting { private get; set; }

    /// <summary>What the status line says.</summary>
    public string Status => _app.Status;

    /// <summary>Presses and releases Ctrl+P.</summary>
    public void PressPrint()
    {
        const KeyboardModifierState control = KeyboardModifierState.Control | KeyboardModifierState.LeftControl;
        _app.Dispatch(KeyEvent("KeyP", 0x50, KeyboardKeyTransition.Down, control));
        _app.Dispatch(KeyEvent("KeyP", 0x50, KeyboardKeyTransition.Up, control));
    }

    /// <summary>Types <paramref name="text"/>, a letter key at a time, as the keyboard layer reports each.</summary>
    public void Type(string text)
    {
        foreach (char character in text)
        {
            string name = char.IsAsciiDigit(character) ? "Digit" + character : "Key" + char.ToUpperInvariant(character);
            Key(name, char.ToUpperInvariant(character), character.ToString());
        }
    }

    /// <summary>Delivers a step of an input method's composition, as the text layer reports it.</summary>
    public void Compose(TextCompositionState state, string text) =>
        _app.Dispatch(UiInputEvent.FromTextComposition(new TextCompositionEvent(NextHeader("test-keyboard"), text, state)));

    private UiInputEvent KeyEvent(string name, int virtualKey, KeyboardKeyTransition transition, KeyboardModifierState modifiers) =>
        UiInputEvent.FromKeyboardKey(new KeyboardKeyEvent(
            NextHeader("test-keyboard"),
            KeyboardKey.FromName(name),
            transition,
            modifiers,
            virtualKey,
            ScanCode: 0,
            RepeatCount: 1,
            IsExtended: false,
            WasDown: false));

    private InputEventHeader NextHeader(string device) =>
        new(InputDeviceId.FromOpaqueValue(device), new InputTimestamp(++_sequence, TimeSpan.TicksPerSecond, "test"), _sequence);

    /// <summary>
    /// Turns the mouse wheel by <paramref name="notches"/> over (<paramref name="x"/>, <paramref name="y"/>) in the
    /// window: a negative turn scrolls the page down.
    /// </summary>
    public void Wheel(double x, double y, double notches) =>
        _app.Dispatch(UiInputEvent.FromMouseWheel(new MouseWheelEvent(
            NextHeader("test-pointer"),
            InputPoint.ClientDeviceIndependentPixels(x, y),
            MouseButtons.None,
            MouseWheelAxis.Vertical,
            notches)));

    /// <summary>Paints what is pending, as a window does when it was invalidated, without stepping the page.</summary>
    public void Paint()
    {
        while (_posted.TryDequeue(out Action? action))
            action();

        if (_host.IsInvalidated)
            _frame = _app.RenderFrame();
    }

    /// <summary>One tick of the window's animation timer, and the frame that it leads to. Answers whether a frame was due.</summary>
    public bool Tick()
    {
        while (_posted.TryDequeue(out Action? action))
            action();

        if (PageHasWork)
        {
            _tickArmed = false;
            _app.StepAnimation();
        }

        if (!_host.IsInvalidated)
            return false;

        _frame = _app.RenderFrame();
        return true;
    }

    /// <summary>What was done to show the page so far.</summary>
    public PageWork Work => _app.Work;

    /// <summary>Whether the page has work the window's animation tick would step.</summary>
    public bool PageHasWork => _app.HasPendingWork || _tickArmed;

    public void Click(double x, double y)
    {
        _app.Dispatch(Button(x, y, MouseButtons.Left, MouseButtonTransition.Down));
        _app.Dispatch(Button(x, y, MouseButtons.None, MouseButtonTransition.Up));
    }

    public void Drag(BPoint start, BPoint end)
    {
        _app.Dispatch(Button(start.X, start.Y, MouseButtons.Left, MouseButtonTransition.Down));
        Move(end.X, end.Y);
        _app.Dispatch(Button(end.X, end.Y, MouseButtons.None, MouseButtonTransition.Up));
    }

    public void ControlKey(string name, int code) =>
        _app.Dispatch(KeyEvent(name, code, KeyboardKeyTransition.Down, KeyboardModifierState.Control));

    public void RightClick(double x, double y)
    {
        _app.Dispatch(Button(x, y, MouseButtons.Right, MouseButtonTransition.Down, MouseButton.Right));
        _app.Dispatch(Button(x, y, MouseButtons.None, MouseButtonTransition.Up, MouseButton.Right));
        _frame = _app.RenderFrame();
    }

    private UiInputEvent Button(double x, double y, MouseButtons held, MouseButtonTransition transition,
        MouseButton button = MouseButton.Left) =>
        UiInputEvent.FromMouseButton(new MouseButtonEvent(
            new InputEventHeader(
                InputDeviceId.FromOpaqueValue("test-pointer"),
                new InputTimestamp(++_sequence, TimeSpan.TicksPerSecond, "test"),
                _sequence),
            InputPoint.ClientDeviceIndependentPixels(x, y),
            held,
            button,
            transition,
            InputEventSource.Synthetic));

    public void Dispose()
    {
        _app.Dispose();
        _profile.Dispose();
        _renderer.Dispose();
        _host.Dispose();
    }
}
