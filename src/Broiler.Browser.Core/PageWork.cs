namespace Broiler.Browser;

/// <summary>How often a window has done what it costs to show a changed page.</summary>
/// <param name="Documents">How often the page's document was made from what its scripts left.</param>
/// <param name="Parses">How often one of them was different, and parsed.</param>
/// <param name="Layouts">How often the page was laid out.</param>
/// <param name="RenderLists">How often a render list was made of the layout.</param>
internal readonly record struct PageWork(int Documents, int Parses, int Layouts, int RenderLists);
