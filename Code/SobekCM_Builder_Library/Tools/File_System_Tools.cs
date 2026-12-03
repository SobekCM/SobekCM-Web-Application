#region Using directives

using SobekCM.Tools;

#endregion

namespace SobekCM.Builder_Library.Tools
{
    /// <summary> Small helper for filesystem enumeration that behaves consistently across operating systems </summary>
    public static class File_System_Tools
    {
        /// <summary> Directory.GetFiles wrapper that matches the search pattern case-insensitively on every OS </summary>
        /// <param name="Path"> Directory to search </param>
        /// <param name="SearchPattern"> Search pattern (e.g. "*.tif") </param>
        /// <returns> Matching file names, same as Directory.GetFiles </returns>
        /// <remarks> .NET matches Directory.GetFiles search patterns case-insensitively on Windows but case-sensitively on
        /// Linux; since scanned/captured files arrive with inconsistent extension casing (e.g. "SCAN01.TIF"), the pattern
        /// always ignores case here, as on Windows ( see SobekCM_File_Utilities.Find_Files, shared with the web code ). </remarks>
        public static string[] GetFiles(string Path, string SearchPattern)
        {
            return SobekCM_File_Utilities.Find_Files(Path, SearchPattern);
        }
    }
}
