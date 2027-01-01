using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Broiler.Cli;

/// <summary>
/// The JSON that the captures write, as opposed to an analysis (<see cref="Analysis.AnalysisJson"/>): indented, with the
/// serializer's defaults otherwise.
/// </summary>
/// <remarks>Nothing here looks up the members of a type when it runs: see <see cref="Analysis.AnalysisJsonTypes"/>.</remarks>
internal static class IndentedJson
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary><paramref name="value"/> as text.</summary>
    public static string Text(JsonNode value) => value.ToJsonString(Options);

    /// <summary>An array of <paramref name="items"/>.</summary>
    public static JsonArray ArrayOf(IEnumerable<JsonObject> items) => new([.. items]);
}

/// <summary>The records a diagnostics bundle writes as they are.</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ResourceRecord[]))]
internal sealed partial class BundleJsonTypes : JsonSerializerContext;
