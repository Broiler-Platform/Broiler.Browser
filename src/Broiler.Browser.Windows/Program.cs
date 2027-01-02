using Broiler.Graphics.Imaging;
using Broiler.Native.Windows;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Runtime.Versioning;

namespace Broiler.Browser;

/// <summary>
/// Entry point for the Broiler browser built on Broiler.Graphics (Win32 + Direct2D).
/// This is the preview shell that replaces the WPF host (<c>Broiler.App</c>).
/// </summary>
[SupportedOSPlatform("windows7.0")]
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // The HTML stack pulls in two physically distinct builds of the same-identity
        // assemblies (e.g. Broiler.Dom is checked out under both Broiler.DOM and the
        // CSS submodule). MSBuild dedups them and drops their runtime entry from deps.json,
        // so the host never probes for them even though the DLLs are in the output folder.
        // Fall back to loading any such assembly directly from the application directory.
        // Not in a program for Native AOT, which has every assembly compiled into it. A build of one runs without this too, as it
        // has the settings of the program (eng/Broiler.NativeAot.props).
        if (RuntimeFeature.IsDynamicCodeSupported)
            AssemblyLoadContext.Default.Resolving += ResolveFromAppDirectory;

        // Composition root: register the concrete image codecs Broiler.Graphics decodes/encodes with.
        BImageCodecs.Use(
            new Broiler.Media.MediaCodecCatalog(Broiler.Media.Image.Managed.ManagedImageCodecs.CreateCodecs()));

        // And what Broiler.HTML.Image draws with. Unasked, it finds that only by loading an assembly by its name, and it does not
        // do so under the settings of a program for Native AOT, which a build of one has too (eng/Broiler.NativeAot.props).
        Broiler.HTML.Graphics.HtmlGraphicsRuntime.EnsureInitialized();

        bool webGL = args.Contains(WebGLSetting.Switch, StringComparer.OrdinalIgnoreCase);
        if (!ConfirmPreviewSafetyNotice(webGL))
            return 0;

        // app.manifest declares PerMonitorV2, and the loader applies that before Main runs — so this
        // call is expected to fail with ERROR_ACCESS_DENIED on the normal apphost launch, and the
        // failure is the *success* case. It stays because it is not redundant everywhere: launching
        // through `dotnet Broiler.Browser.Windows.dll` uses the host's manifest rather than ours, and
        // there this is the only thing that makes the process DPI-aware. Either way awareness must be
        // settled before the first window exists; Direct2DWindow reads the live DPI from creation on.
        _ = WindowNative.SetProcessDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2.

        string? initialUrl = args.FirstOrDefault(static arg =>
            !string.IsNullOrWhiteSpace(arg) && !arg.Equals(WebGLSetting.Switch, StringComparison.OrdinalIgnoreCase));

        try
        {
            // The process's one profile: its cookies and network session serve every request the
            // window makes. Declared first so it is disposed last, after the window that uses it.
            using var profile = BrowserProfile.CreateDefault();
            using var canvasContexts = webGL ? WebGLSetting.TurnOn() : null;
            using var window = new BrowserWindow(initialUrl, profile, canvasContexts);
            return window.Run();
        }
        catch (Exception ex)
        {
            WindowNative.MessageBox(IntPtr.Zero, ex.ToString(), "Broiler", MbIconError | MbOk);
            return 1;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Main adds it only where assemblies can be loaded, and nothing is trimmed there.")]
    private static Assembly? ResolveFromAppDirectory(AssemblyLoadContext context, AssemblyName name)
    {
        if (string.IsNullOrEmpty(name.Name))
            return null;

        string candidate = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
        return File.Exists(candidate) ? context.LoadFromAssemblyPath(candidate) : null;
    }

    private static bool ConfirmPreviewSafetyNotice(bool webGL)
    {
        string message =
            "Broiler is an early preview; some human review records are still pending.\n\n" +
            "Risks: HTML/CSS/JS, images, downloads, network/file access, and Windows interop are not security-hardened. JavaScript is not a sandbox.\n\n" +
            "Recommendation: use controlled content only. Test unknown content in a VM or sandbox, restrict host, file, and network access, and use resource limits.\n\n" +
            (webGL ? WebGLSetting.Notice + "\n\n" : string.Empty) +
            "Choose OK to continue or Cancel to exit.";

        return WindowNative.MessageBox(IntPtr.Zero, message, "Broiler Preview - Safety Notice", MbIconWarning | MbOkCancel) == IdOk;
    }

    private const uint MbOk = 0x00000000;
    private const uint MbOkCancel = 0x00000001;
    private const uint MbIconError = 0x00000010;
    private const uint MbIconWarning = 0x00000030;
    private const int IdOk = 1;
}
