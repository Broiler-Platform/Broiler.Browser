using System.Runtime.CompilerServices;

namespace Broiler.Browser.Core.Tests;

/// <summary>What the heads compose before they open a window, and these tests open one without it.</summary>
internal static class TestComposition
{
    /// <summary>Broiler.Graphics reads and writes images only through the codecs that its host registers.</summary>
    [ModuleInitializer]
    internal static void RegisterImageCodecs() =>
        Broiler.Graphics.Imaging.BImageCodecs.Use(
            new Broiler.Media.MediaCodecCatalog(Broiler.Media.Image.Managed.ManagedImageCodecs.CreateCodecs()));
}
