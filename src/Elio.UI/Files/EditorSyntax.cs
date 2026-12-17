using System.IO;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using System.Xml;

namespace Elio.UI.Files;

/// <summary>
/// The syntax coloring a file is opened with: the definitions the code editor reads for itself, looked up by the
/// extension of the file, with a choice of its own for a file whose kind is not known here.
/// </summary>
/// <remarks>
/// The definitions are the editor's own, read once and kept, so a language it knows is colored without anything
/// to write here. A name that is not one of them, and an extension it does not know, are answered with none, and
/// the file is then shown in the one color the editor draws text in.
/// </remarks>
internal static class EditorSyntax
{
    // The editor reads its definitions for itself, and the one it reads them into is what a file is looked up in.
    // The editor reads its definitions for itself, and the one it reads them into is what a file is looked up in.
    private static HighlightingManager Manager => HighlightingManager.Instance;

    /// <summary>The definitions there are, by name, for the choice a file's own coloring is set with.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. Manager.HighlightingDefinitions.Select(one => one.Name).OrderBy(name => name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// The coloring of one file: the one its own name asks for when it names one, and otherwise the one the
    /// editor knows for the extension of the file. Null for a file of a kind not known here.
    /// </summary>
    public static IHighlightingDefinition? Of(string? path, string? name)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            IHighlightingDefinition? chosen = Manager.GetDefinition(name.Trim());
            if (chosen is not null) return chosen;
        }

        return string.IsNullOrWhiteSpace(path) ? null : Manager.GetDefinitionByExtension(Path.GetExtension(path.Trim()));
    }
}
