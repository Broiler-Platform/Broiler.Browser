# Feature Card: Broiler Browser

## Identity

| Field | Value |
| --- | --- |
| Name | Broiler Browser (`Broiler.Browser`) |
| Kind | Native browser application and headless developer tools |
| Status | Preview. [Human review](HUMAN_REVIEW.md) is pending. |
| Repository | [Broiler-Platform/Broiler.Browser](https://github.com/Broiler-Platform/Broiler.Browser) |
| Platforms | .NET 10 on Windows, Linux (X11/OpenGL), and Android (API 24 and later) |
| Entry points | `Broiler.Browser.Windows`, `Broiler.Browser.Linux`, `Broiler.Browser.Android`, and `Broiler.Cli` |
| References | [README](README.md) · [Command line](docs/command-line.md) · [Compatibility roadmap](docs/fingerprinting-compatibility-roadmap.md) |

## Short Brief

Broiler Browser opens web pages and local HTML files on Windows, Linux, and Android. Developers can use the same page-loading pipeline from the command line to capture a page, inspect its DOM, and diagnose rendering or script failures.

## Medium Brief

The browser brings the Broiler rendering and JavaScript components together in a native window. You can follow links, move through page history, save favorites, edit forms, and print the current document. Print layout uses the values you entered and applies the page’s print styles. Each platform supplies its own window, input handling, and printing services.

For a page that looks wrong, start with a screenshot and the HTML left after scripts ran. The headless CLI can collect both, evaluate JavaScript expressions in the loaded page, and report script errors and network requests. This makes it possible to compare the document a page produced with the result the browser drew.

The preview is intended for evaluation and compatibility testing. Some web APIs remain incomplete. Broiler.JS provides no security sandbox, so use trusted test pages and restrict the host capabilities exposed to scripts.

### Highlights

- Browse and print with a shared interface across three native platforms.
- Capture a viewport or a full page as PNG or JPEG.
- Investigate failures with DOM snapshots, expression results, and diagnostic reports.

## Full Brief

### Overview and architecture

[`BrowserApp`](src/Broiler.Browser.Core/BrowserApp.cs) manages navigation, history, favorites, and the page viewport. [Broiler.App](src/Broiler.App) supplies shared loading and rendering code. Broiler.HtmlBridge connects the DOM, renderer, and script engine. The platform projects provide the native window and device services.

### Feature inventory

| Feature | Status | Scope and limits |
| --- | --- | --- |
| Navigation | Implemented | Address bar, Back, Forward, Reload, Stop, favorites, fragment navigation, and [script-initiated navigation](docs/script-initiated-navigation.md). |
| Forms | Implemented for common controls | Edit text, select options, toggle checkboxes and radio buttons, and submit URL-encoded form values. |
| Networking | Implemented | [HTTP/2 with HTTP/1.1 fallback](docs/http2-support.md). Navigations and subresources share a profile’s network session and in-memory cookies. HTTP/3 is disabled. |
| Printing | Partial | Print the live document through Windows, Linux CUPS, or Android. Frame contents, CSS `@page` sizing and margins, and script-triggered printing are unsupported. |
| WebGL | Experimental, off by default | `webgl` and `webgl2` with the switch `--webgl`, on Linux and Windows. It does not conform to the specification yet, and pages' shaders run in the graphics driver. Read [what that means](docs/webgl.md). |
| Headless capture | Implemented | Export HTML or text after script execution, capture images, and write JavaScript evaluation results as JSON. |
| Diagnostics | Implemented | Analyze a page, collect diagnostic files, run engine smoke tests, or reproduce layout failures with a seed. |
| Alternative JavaScript engine | Experimental | In the [VM configurations](docs/vm-javascript-profile.md) pages run on Broiler.VM, and `Release-VM` publishes as one Native AOT executable. The releases use Broiler.JS. |

### Surfaces, formats, and integrations

The desktop shortcuts are **Alt+Left**, **Alt+Right**, **F5**, and **Ctrl+P**. The [CLI reference](docs/command-line.md) covers batch capture and output formats. The separate [Traffic CLI](docs/traffic-cli.md) records Windows network traffic with TShark and Npcap.

### Dependencies and ecosystem

The native apps and CLI share `Broiler.Browser.Core`. Broiler.Net handles requests and cookies. Broiler.DOM, CSS, HTML, HtmlBridge, and JS process pages. Broiler.Hosting, UI, Input, and Graphics support the native interface. See [central package versions](Directory.Packages.props).

### Security, quality, and review

The [CI workflow](.github/workflows/ci.yml) builds the native apps and runs browser and CLI tests. These checks cover specific behaviors and do not establish full web compatibility or security isolation. See the [review register](HUMAN_REVIEW.md), [Apache 2.0 license](LICENSE), and [third-party notices](THIRD_PARTY_NOTICES.md).

### Build, run, and test

From the Browser repository on Windows with the .NET 10 SDK installed, run the following commands. The [README](README.md#getting-started) also covers Linux and Android.

```bash
dotnet build Broiler.Windows.Browser.slnx -c Release
dotnet run --project src/Broiler.Browser.Windows/Broiler.Browser.Windows.csproj -c Release
dotnet test Broiler.Browser.Tests.slnx -c Release
```
