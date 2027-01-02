# Pages that draw with WebGL, and what Chromium makes of them

| Page | What it has |
| --- | --- |
| `triangle.html` | One triangle with a colour at each corner, in WebGL 1. It is drawn 30 times |
| `cube.html` | A lit cube with a texture, which comes from a canvas of two dimensions, in WebGL 2. It turns for 30 frames |
| `babylon.html` | A scene of [Babylon.js](https://www.babylonjs.com) 9.40.0: materials, two lights, a shadow, something transparent |
| `pixi.html` | A scene of [PixiJS](https://pixijs.com) 8.24.0: shapes, sprites, a mask, a blend mode, a blurred circle |

Every page comes to the same last frame each time, and then goes to `#done`.

`chromium/` has the pictures that Chromium 159.0.8154.112 takes of them, at 400 by 300 pixels and with
its own software driver. `WebGLSceneTests` shows each page in the browser's window, and compares.

## The tolerance

**At most one pixel in 200 may differ by more than 8 of 255 in any channel, and for the first two pages
at most one in 1,000.** No two graphics drivers draw the same pixels: they may differ in where an edge
ends, and in the last bit of each number. On 2027-01-02, with Mesa's software driver, this was

| Page | Pixels that differ by more than 8 | Largest difference |
| --- | --- | --- |
| `triangle.html` | none | 1 |
| `cube.html` | 18 (0.01 %) | 39 |
| `babylon.html` | 76 (0.06 %) | 76 |
| `pixi.html` | 291 (0.24 %) | 57 |

All of them lie on edges.

## The two libraries

They are not in this repository: Babylon.js alone has 9 MB. Get them from npm, and say where they are:

```bash
node scripts/webgl-scenes.mjs fetch webgl-libraries
```

```bash
BROILER_WEBGL_LIBRARIES=$PWD/webgl-libraries dotnet test src/Broiler.Browser.Core.Tests -c Release --filter WebGLSceneTests
```

Without `BROILER_WEBGL_LIBRARIES`, the tests of these two pages are skipped. Broiler.JS needs the better
part of a minute to compile Babylon.js.

## Taking the pictures again

With a new version of a library, or after a change of a page, take them again and look at them:

```bash
node scripts/webgl-scenes.mjs record webgl-libraries
```
