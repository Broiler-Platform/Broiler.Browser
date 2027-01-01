using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Broiler.Cli.Analysis;

/// <summary>How every JSON file of an analysis is written.</summary>
internal static class AnalysisJson
{
    /// <summary>
    /// Indented, camel-cased, nulls kept, and without the HTML-safe escaping the default encoder
    /// applies. The files are read by people and by tools, never embedded in a page, so a URL or a
    /// selector reads as <c>a &gt; b</c> and <c>?a=1&amp;b=2</c> rather than as <c>></c> and
    /// <c>&</c>.
    /// </summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters =
        {
            new JsonStringEnumConverter<FindingSeverity>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<BodyState>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<PhaseOutcome>(JsonNamingPolicy.CamelCase),
        },
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        TypeInfoResolver = AnalysisJsonTypes.Default,
    };

    /// <summary>Writes <paramref name="value"/> to <paramref name="path"/>, creating its directory.</summary>
    /// <typeparam name="T">One of the types that <see cref="AnalysisJsonTypes"/> names.</typeparam>
    public static void Write<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        File.WriteAllText(path, Text(value));
    }

    /// <summary><paramref name="value"/> as JSON, with <paramref name="options"/> or else <see cref="Options"/>.</summary>
    /// <typeparam name="T">One of the types that <see cref="AnalysisJsonTypes"/> names.</typeparam>
    public static string Text<T>(T value, JsonSerializerOptions? options = null) =>
        JsonSerializer.Serialize(value, (JsonTypeInfo<T>)(options ?? Options).GetTypeInfo(typeof(T)));
}

/// <summary>
/// What an analysis writes. The members of these types are known when the command line is compiled, and not looked up when it
/// runs, so Native AOT, which keeps nothing that is only looked up, writes the same files.
/// </summary>
[JsonSerializable(typeof(AnalysisReport))]
[JsonSerializable(typeof(AnalysisCheckpoint))]
[JsonSerializable(typeof(IReadOnlyList<BridgePhase>))]
[JsonSerializable(typeof(IReadOnlyList<NetworkEntry>))]
[JsonSerializable(typeof(NetworkEvent))]
[JsonSerializable(typeof(ExceptionFile))]
[JsonSerializable(typeof(JsonObject))]
internal sealed partial class AnalysisJsonTypes : JsonSerializerContext;
