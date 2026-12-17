namespace Elio.Core;

/// <summary>What the build of the program decided about where it keeps its own.</summary>
/// <remarks>
/// A build that is told <c>-p:PortableMode=true</c> keeps everything beside the program; anything else
/// uses the folder the current user's data is kept in. The switch is a compile-time define so that
/// the answer is baked into the assembly rather than looked up at run time.
/// </remarks>
public static class ProgramBuildSettings
{
#if ELIO_PORTABLE_BY_DEFAULT
    /// <summary>Whether this build keeps its data beside it rather than under the current user.</summary>
    public static bool PreserveDataBesideTheProgram = true;
#else
    /// <summary>Whether this build keeps its data beside it rather than under the current user.</summary>
    public static bool PreserveDataBesideTheProgram = false;
#endif
}
