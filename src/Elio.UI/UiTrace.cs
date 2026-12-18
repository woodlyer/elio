using System.Diagnostics;
using Elio.Core;

namespace Elio.UI;

/// <summary>
/// Writes what the interface puts over a terminal, and when, into a file: the list of suggested commands, the line
/// that says what a terminal is connected to, the find bar, and what an input method is composing. Nothing is written
/// unless <c>ELIO_TRACE_UI=1</c> is set, so a copy that is not being looked into writes nothing at all.
/// </summary>
/// <remarks>
/// A screen recording shows that something appeared without showing what it was, and a picture of it cannot be read
/// by a program. This makes the answer a line of text instead: which of them appeared, and at what moment.
/// </remarks>
internal static class UiTrace
{
    private static readonly bool On = Environment.GetEnvironmentVariable("ELIO_TRACE_UI") == "1";

    /// <summary>Whether anything is being written at all.</summary>
    public static bool Enabled => On;

    private static readonly object Gate = new();

    private static string Path => System.IO.Path.Combine(ElioPaths.DataDirectory, "ui-trace.log");

    /// <summary>Notes that something was shown, hidden or changed.</summary>
    public static void Note(string what)
    {
        if (!On) return;

        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(ElioPaths.DataDirectory);
                System.IO.File.AppendAllText(Path, $"{DateTime.Now:HH:mm:ss.fff}  {what}\n");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A log that cannot be written is not worth stopping the program for.
        }
    }
}
