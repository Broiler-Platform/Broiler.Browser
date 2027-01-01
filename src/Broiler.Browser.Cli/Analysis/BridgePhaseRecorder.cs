using Broiler.HtmlBridge.Core.Diagnostics;

namespace Broiler.Cli.Analysis;

/// <summary>A piece of the bridge's work, how long it took in all and how often it was done.</summary>
internal sealed record BridgePhase(string Phase, double Ms, int Count);

/// <summary>Measures DOM construction and binding work, which is outside JavaScript turn timings.</summary>
internal sealed class BridgePhaseRecorder : IDisposable
{
    private readonly bool _previous = BridgePhaseTrace.Enabled;
    private readonly IReadOnlyDictionary<string, (double Ms, int Count)> _before = BridgePhaseTrace.Totals();

    public BridgePhaseRecorder() => BridgePhaseTrace.Enabled = true;

    public IReadOnlyList<BridgePhase> Snapshot() => [.. BridgePhaseTrace.Totals()
        .Select(pair =>
        {
            _before.TryGetValue(pair.Key, out var earlier);
            return new BridgePhase(pair.Key.Trim(), Math.Round(pair.Value.Ms - earlier.Ms, 2), pair.Value.Count - earlier.Count);
        })
        .Where(static phase => phase.Count > 0)];

    public void Dispose() => BridgePhaseTrace.Enabled = _previous;
}
