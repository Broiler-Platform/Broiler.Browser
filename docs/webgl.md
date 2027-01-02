# WebGL

Broiler Browser can draw `webgl` and `webgl2`. It is **off**, and this page says how to turn it on, what
that means, and how the pictures get on screen.

## Turning it on

Start the browser, or the command line, with `--webgl`:

```bash
dotnet run --project src/Broiler.Browser.Linux/Broiler.Browser.Linux.csproj -c Release -- --webgl https://example.com
```

```bash
dotnet run --project src/Broiler.Browser.Cli/Broiler.Browser.Cli.csproj -c Release -- --webgl --capture-image page.html --output page.png
```

The Windows browser takes the same switch. The Android app has no switch yet, so WebGL stays off there.
Nothing remembers the choice: the next start is without WebGL again.

Without the switch, `getContext('webgl')` answers `null`, as in any browser that cannot do it, and
`WebGLRenderingContext` is not there.

## What you should know before you do

**This implementation does not conform to the WebGL specification yet.** Khronos, which owns the name,
asks that a browser says so, and that it does not offer WebGL by default before it passes every test of
the conformance suite. Pages can look wrong, or not work.

**A page's shaders run in your graphics driver, in the process of the browser.** All scripts and shaders
are checked first, and a shader that could reach memory outside of its page is refused or rewritten. But:

- A fault in the driver can end the browser, and might do worse. Chromium has a process of its own for
  this. Broiler has not.
- Nothing stops a page that draws for too long. The browser then waits for it, and the whole desktop may.

So turn it on for pages that you trust.

**A page does not learn which graphics card you have.** The renderer is "Broiler WebGL" for every page,
and there is no `WEBGL_debug_renderer_info`. What a card can do still differs, and a page can find that
out, so WebGL makes you easier to recognise.

## What it needs

A graphics driver that promises to keep shaders within their buffers:

- On Linux, one for OpenGL ES 3.0. Mesa is one, with a graphics card and without.
- On Windows, the card's own for OpenGL 4.3 or later. Windows itself brings none that will do, so a PC
  without a proper graphics driver, such as many virtual machines, has no WebGL. Nobody has tried it on a
  Windows PC yet.

If there is none, pages get no context, and the program says why when it starts.

## How a picture gets on screen

1. The page draws into a buffer on the graphics card. When the frame is over, its pixels come back to
   the memory of the browser.
2. The document that the renderer gets has a number for each canvas. The session of the page has a
   surface for each number, which always shows the newest picture.
3. The window's render list has an image of that surface. To show the next frame, the window draws the
   same list again. The page is not laid out again, and not even looked at.

The canvas of two dimensions goes the same way. See [the load window](browser-load-window-pump.md) for
what runs when.

Before, the document had a picture of every canvas in it, as a PNG, and the page was parsed and laid out
for each. For a page with little more than a canvas of 1280 by 720 pixels, one frame cost this much, in
milliseconds and without the scripts and the painting of the window (2027-01-02, four CPU cores, Mesa's
software driver):

| | Before | Now |
| --- | --- | --- |
| Canvas of two dimensions | 91 to 235, as well as the picture compresses | 0.8 |
| WebGL | | 1.0 to 1.5 |
| … without alpha | | 2.5 |
| … with smooth edges, which is the default | | 5.6, and 4 of these the driver needs to make one pixel of four samples |

## How it compares with Chromium

Four pages are shown in the window by the tests and compared with Chromium's pictures of them: a triangle, a
textured cube, a scene of Babylon.js and one of PixiJS. They look the same, apart from single pixels at
edges. The [tolerance](../src/Broiler.Browser.Core.Tests/WebGLScenes/README.md#the-tolerance) is written
down there.

Large libraries take long to start, because the JavaScript engine compiles them first: Babylon.js about 50
seconds on Broiler.JS and 15 on Broiler.VM. After that, its scene takes 11 milliseconds of script for a
frame of 1280 by 720 pixels.

## What does not work yet

- **A page that draws with a timer stops after five seconds.** The window runs what is due within five
  seconds of the load or of the last input, because a page with an interval would never come to rest. An
  animation with `requestAnimationFrame` goes on.
- **`failIfMajorPerformanceCaveat`** gets no context: the pictures go through the memory of the CPU.
- There are no `ImageBitmap` and no `OffscreenCanvas`, and video cannot be a texture.

## Where it is

| | |
| --- | --- |
| `WebGLSetting` in [`src/Broiler.Browser.Core`](../src/Broiler.Browser.Core/WebGLSetting.cs) | The switch, its text, and the options for the driver |
| `Broiler.HtmlBridge.WebGL` | Gives canvases their contexts |
| `Broiler.Graphics.WebGL` and the packages beside it | WebGL itself: the checks, the shaders, the driver. Its design and roadmap are in the [Broiler.Graphics repository](https://github.com/Broiler-Platform/Broiler.Graphics/tree/main/docs/webgl) |
