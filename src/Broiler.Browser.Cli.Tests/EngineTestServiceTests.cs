namespace Broiler.Cli.Tests;

/// <summary>
/// <c>--test-engines</c> asks the engine the browser composes, not one of its own.
/// </summary>
[Collection(CaptureCollection.Name)]
public sealed class EngineTestServiceTests
{
    /// <summary>The engine this build of the command line runs pages on.</summary>
    internal const string Engine =
#if BROILER_VM_JS
        "Broiler.VM";
#else
        "Broiler.JS";
#endif

    [Fact(Timeout = 600000)]
    public void Every_Engine_Passes()
    {
        Assert.All(new EngineTestService().RunAll(), result => Assert.True(result.Passed, result.Error));
    }

    [Fact(Timeout = 600000)]
    public void The_JavaScript_Result_Names_The_Engine_This_Build_Composes()
    {
        Assert.Equal(Engine, new EngineTestService().TestJavaScript().EngineName);
    }
}
