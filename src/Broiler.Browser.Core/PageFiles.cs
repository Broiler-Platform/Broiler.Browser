using Broiler.HtmlBridge;

namespace Broiler.Browser;

/// <summary>
/// A file the user chose in the window's picker, as the page's file input receives it: its name, its
/// media type, its time and its bytes (<see cref="ChosenFile"/>).
/// </summary>
/// <remarks>
/// The type is what Chromium gives a picked file, which it decides from the file's extension: a table of
/// the common ones here, and the empty string -- as a <c>.bin</c> has in Chromium (measured) -- for one it
/// does not know.
/// </remarks>
internal static class PageFiles
{
    /// <summary>The file at <paramref name="path"/> as the page receives it, or null when it cannot be read.</summary>
    internal static ChosenFile? Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return new ChosenFile(info.Name, TypeOf(info.Extension), new DateTimeOffset(info.LastWriteTimeUtc), File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static readonly (string Extension, string Type)[] Types =
    [
        (".txt", "text/plain"), (".text", "text/plain"),
        (".htm", "text/html"), (".html", "text/html"),
        (".css", "text/css"),
        (".js", "text/javascript"), (".mjs", "text/javascript"),
        (".json", "application/json"),
        (".xml", "text/xml"),
        (".csv", "text/csv"),
        (".pdf", "application/pdf"),
        (".zip", "application/zip"),
        (".png", "image/png"),
        (".jpg", "image/jpeg"), (".jpeg", "image/jpeg"),
        (".gif", "image/gif"),
        (".webp", "image/webp"),
        (".avif", "image/avif"),
        (".bmp", "image/bmp"),
        (".svg", "image/svg+xml"),
        (".ico", "image/vnd.microsoft.icon"),
        (".mp3", "audio/mpeg"),
        (".wav", "audio/wav"),
        (".ogg", "audio/ogg"),
        (".mp4", "video/mp4"),
        (".webm", "video/webm"),
    ];

    /// <summary>The media type a file named with <paramref name="extension"/> has, as Chromium decides it; empty when unknown.</summary>
    internal static string TypeOf(string extension) =>
        Array.Find(Types, known => known.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase)).Type ?? string.Empty;

    /// <summary>
    /// What a file input's <c>accept</c> names, as the file dialog's patterns (<c>*.png;*.pdf</c>): its extensions,
    /// and those the table has for its media types, a whole kind (<c>image/*</c>) included. Null when it names
    /// nothing, or a type the table does not know: the dialog would hide files the page asked for.
    /// </summary>
    internal static string? PatternsFor(string accept)
    {
        List<string> patterns = [];
        foreach (string token in accept.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith('.'))
            {
                patterns.Add("*" + token.ToLowerInvariant());
                continue;
            }

            // Anything else is a media type, or nothing the page can mean.
            if (!token.Contains('/'))
                continue;

            string[] known =
            [
                .. Types.Where(entry => token.EndsWith("/*", StringComparison.Ordinal)
                        ? entry.Type.StartsWith(token[..^1], StringComparison.OrdinalIgnoreCase)
                        : entry.Type.Equals(token, StringComparison.OrdinalIgnoreCase))
                    .Select(static entry => "*" + entry.Extension),
            ];
            if (known.Length == 0)
                return null;
            patterns.AddRange(known);
        }

        return patterns.Count == 0 ? null : string.Join(';', patterns.Distinct());
    }

    /// <summary><paramref name="held"/> and <paramref name="file"/>, unless it is one of them already, unchanged.</summary>
    internal static IReadOnlyList<ChosenFile> Add(IReadOnlyList<ChosenFile> held, ChosenFile file) =>
        held.Any(other => other.Name == file.Name && other.LastModified == file.LastModified && other.Content.AsSpan().SequenceEqual(file.Content))
            ? held
            : [.. held, file];
}
