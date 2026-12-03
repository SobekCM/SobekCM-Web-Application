#region Using directives

using System;
using System.Collections.Generic;
using System.IO;

#endregion

namespace SobekCM.Tools
{
    /// <summary> Class contains static methods used for working with files, or
    /// directories of files </summary>
    public static class SobekCM_File_Utilities
    {
        /// <summary> Dletes a set of folders and files recursively </summary>
        /// <param name="Folder"> Top folder to delete </param>
        /// <returns> TRUE if successful, otherwise FALSE </returns>
        public static bool Delete_Folders_Recursively(string Folder)
        {
            try
            {
                var subdirs = new List<string>();
                recurse_folders(Folder, subdirs);

                foreach (string thisSubFolder in subdirs)
                {
                    // Delete all files
                    foreach (string thisFile in Directory.GetFiles(thisSubFolder))
                        File.Delete(thisFile);

                    Directory.Delete(thisSubFolder);
                }
            }
            catch (Exception)
            {
                return false;
            }

            return true;
        }

        private static void recurse_folders(string Folder, List<string> Nodes)
        {
            foreach (string subFolder in Directory.GetDirectories(Folder))
            {
                recurse_folders(subFolder, Nodes);
            }

            Nodes.Add(Folder);
        }

        // Directory.GetFiles( folder, pattern ) matches the pattern ignoring case on Windows but not on Linux, where "*.jpg"
        // skips PAGE01.JPG.  These are the options Directory.GetFiles uses ( hidden files included, an unreadable folder still
        // throws, DOS wildcards ), except that the pattern always ignores case, as it always has on Windows.
        private static readonly EnumerationOptions anyCaseTop = new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseInsensitive,
            MatchType = MatchType.Win32,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            RecurseSubdirectories = false
        };

        private static readonly EnumerationOptions anyCaseAll = new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseInsensitive,
            MatchType = MatchType.Win32,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            RecurseSubdirectories = true
        };

        /// <summary> Enumeration options that match a search pattern ignoring case on every operating system, otherwise as
        /// Directory.GetFiles( folder, pattern, option ) does </summary>
        /// <param name="Option"> Whether to search sub-folders too </param>
        public static EnumerationOptions Any_Case(SearchOption Option = SearchOption.TopDirectoryOnly)
        {
            return (Option == SearchOption.AllDirectories) ? anyCaseAll : anyCaseTop;
        }

        /// <summary> Directory.GetFiles( Folder, Pattern ), matching the pattern ignoring case on every operating system
        /// ( as Windows always has ), so "*.jpg" also finds PAGE01.JPG on Linux </summary>
        /// <param name="Folder"> Folder to search </param>
        /// <param name="Pattern"> Search pattern, i.e. "*.jpg" </param>
        /// <param name="Option"> Whether to search sub-folders too </param>
        /// <returns> Full names of the matching files </returns>
        public static string[] Find_Files(string Folder, string Pattern, SearchOption Option = SearchOption.TopDirectoryOnly)
        {
            return Directory.GetFiles(Folder, Pattern, Any_Case(Option));
        }

        /// <summary> Directory.EnumerateFiles( Folder, Pattern ), matching the pattern ignoring case on every operating system </summary>
        /// <param name="Folder"> Folder to search </param>
        /// <param name="Pattern"> Search pattern, i.e. "*.jpg" </param>
        /// <param name="Option"> Whether to search sub-folders too </param>
        /// <returns> Full names of the matching files </returns>
        public static IEnumerable<string> Enumerate_Files(string Folder, string Pattern, SearchOption Option = SearchOption.TopDirectoryOnly)
        {
            return Directory.EnumerateFiles(Folder, Pattern, Any_Case(Option));
        }

        /// <summary> Directory.GetDirectories( Folder, Pattern ), matching the pattern ignoring case on every operating system </summary>
        /// <param name="Folder"> Folder to search </param>
        /// <param name="Pattern"> Search pattern </param>
        /// <param name="Option"> Whether to search sub-folders too </param>
        /// <returns> Full names of the matching folders </returns>
        public static string[] Find_Directories(string Folder, string Pattern, SearchOption Option = SearchOption.TopDirectoryOnly)
        {
            return Directory.GetDirectories(Folder, Pattern, Any_Case(Option));
        }

        /// <summary> Returns file names from given top folder that comply to given filters </summary>
        /// <param name="SourceFolder">Folder with files to retrieve</param>
        /// <param name="Filters">Multiple file filters separated by | character</param>
        /// <returns>Array of string file names that meet given filters</returns>
        /// <remarks> Each filter ignores case on every operating system ( see <see cref="Find_Files"/> ) </remarks>
        public static string[] GetFiles(string SourceFolder, string Filters)
        {
            return GetFiles(SourceFolder, Filters, SearchOption.TopDirectoryOnly);
        }


        /// <summary> Returns file names from given folder that comply to given filters </summary>
        /// <param name="SourceFolder">Folder with files to retrieve</param>
        /// <param name="Filters">Multiple file filters separated by | character</param>
        /// <param name="SearchOption">File.IO.SearchOption, could be AllDirectories or TopDirectoryOnly</param>
        /// <returns>Array of string file names that meet given filters</returns>
        public static string[] GetFiles(string SourceFolder, string Filters, SearchOption SearchOption)
        {
            // List will hold all file names, in the order found
            var alFiles = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            // Create an array of filter string
            string[] multipleFilters = Filters.Split('|');

            // for each filter find mathing file names
            foreach (string fileFilter in multipleFilters)
            {
                // add found file names to array list
                string[] theseFiles = Find_Files(SourceFolder, fileFilter, SearchOption);

                // Add each file, if not alreay present ( a file may appear in multiple filters )
                foreach (string thisFile in theseFiles)
                {
                    if (seen.Add(thisFile))
                        alFiles.Add(thisFile);
                }
            }

            // returns string array of relevant file names
            return alFiles.ToArray();
        }


    }
}
