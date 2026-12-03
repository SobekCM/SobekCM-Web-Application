#region Using directives

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

#endregion

namespace SobekCM.Resource_Object.Utilities
{

    #region Definitions of delegates

    /// <summary> Delegate for the custom event which is fired when the status
    /// string on the main form needs to change </summary>
    public delegate void Image_Creation_New_Status_String_Delegate(string NewMessage, long ParentLogID, string BibID_VID);

    /// <summary> Delegate for the custom event which is fired when the progress
    /// bar should change. </summary>
    public delegate void Image_Creation_New_Progress_Delegate(int Value, int Max);

    /// <summary> Delegate for the custom event which is fired when all the processing is complete </summary>
    public delegate void Image_Creation_Process_Complete_Delegate(int Packages_Processed, int JPEG2000_Warnings);

    #endregion

    /// <summary> Proceessor class is used for creatig image derivatives for a single package 
    /// destined for a SobekCM library, including thumbnails, jpeg images, and a service jpeg2000 file </summary>
    public class Image_Derivative_Creation_Processor
    {
        private bool catastrophic_failure_detected;
        private int consecutive_image_creation_error;
        private readonly bool create_qc_images;
        private bool errorEncountered;
        private bool first_jpeg_successfully_created;

        private readonly string image_magick_path;

        private readonly int jpeg_height;
        private readonly int jpeg_width;
        private readonly string kakadu_path;
        private readonly string temp_folder;
        private readonly int thumbnail_height;
        private readonly int thumbnail_width;
        private readonly bool create_jpeg2000_images;
        private readonly bool create_jpeg_images;


        /// <summary> Constructor for a new instance of the Image_Derivative_Creation_Processor class </summary>
        /// <param name="Image_Magick_Path"> Path (and executable name) for the image magick files for processing JPEG images </param>
        /// <param name="Kakadu_Path"> Path to the Kakadu library for creating JPEG2000's </param>
        /// <param name="Create_JPEGs"> Flag indicates whether JPEGs should be created </param>
        /// <param name="Create_JPEG2000s"> Flag indicates whether JPEG2000s should be created </param>
        /// <param name="JPEG_Width"> Width for the JPEGs to be generated </param>
        /// <param name="JPEG_Height"> Height for the JPEGs to be generated </param>
        /// <param name="Create_QC_Images"> Flag indicates if medium size JPEGs should be created for the QC windows application </param>
        /// <param name="Thumbnail_Width"> Width of the bounding box for the thumbnail </param>
        /// <param name="Thumbnail_Height"> Height of the bounding box for the thumbnail </param>
        /// <param name="TempFolder"> Temporary folder, if a temporary folder should be used for processing </param>
        public Image_Derivative_Creation_Processor(string Image_Magick_Path, string Kakadu_Path, bool Create_JPEGs, bool Create_JPEG2000s, int JPEG_Width, int JPEG_Height, bool Create_QC_Images, int Thumbnail_Width, int Thumbnail_Height, string TempFolder)
        {
            // Save all the parameters
            image_magick_path = Image_Magick_Path;
            kakadu_path = Kakadu_Path;
            create_jpeg_images = Create_JPEGs;
            create_jpeg2000_images = Create_JPEG2000s;
            create_qc_images = Create_QC_Images;
            jpeg_width = JPEG_Width;
            jpeg_height = JPEG_Height;
            thumbnail_height = Thumbnail_Height;
            thumbnail_width = Thumbnail_Width;
            temp_folder = TempFolder;

            //// Save the location for temporary files
            //temp_folder = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            //temp_folder = temp_folder + "\\SobekCM\\Temporary";
        }

        /// <summary> Gets the count of the number of failures Kakadu experienced while creating JPEG2000 derivatives </summary>
        public int Kakadu_Failures { get; private set; }

        /// <summary> Custom event is fired when the task string on the 
        /// main form needs to change. </summary>
        public event Image_Creation_New_Status_String_Delegate New_Task_String;

        /// <summary> Custom event is fired when an error is encountered during image creation. </summary>
        public event Image_Creation_New_Status_String_Delegate Error_Encountered;

        /// <summary> Custom event is fired when the progress bar
        /// on the main form needs to change.  </summary>
        public event Image_Creation_New_Progress_Delegate New_Progress;

        /// <summary> Custom event is fired when all processing is complete </summary>
        public event Image_Creation_Process_Complete_Delegate Process_Complete;


        /// <summary> Processes a single package </summary>
        /// <param name="TifFiles"> List of TIFF files </param>
        /// <param name="ParentLogId"> Primary key to the parent log entery if this is performed by the builder </param>
        /// <param name="Package_Directory"> Directory for the package </param>
        /// <param name="BibID"> Bibliographic id for the item to derive images for </param>
        /// <param name="VID"> Volume id for the item to derive images for </param>
        public bool Process(string Package_Directory, string BibID, string VID, string[] TifFiles, long ParentLogId)
        {
            // Ensure the directory does not end in a trailing separator for later work
            Package_Directory = Path.TrimEndingDirectorySeparator(Package_Directory);

            string processFolder = Package_Directory;

            // Was a temporary processing folder location given?  If so and it doesn't exist create it
            if (!String.IsNullOrEmpty(temp_folder))
            {
                try
                {
                    // Create the temp folder
                    if (!Directory.Exists(temp_folder))
                    {
                        Directory.CreateDirectory(temp_folder);
                    }
                    processFolder = temp_folder;
                }
                catch
                {
                    // Just don't use the temp folder if unable to create it for whatever reason
                }
            }

            Kakadu_Failures = 0;
            consecutive_image_creation_error = 0;
            catastrophic_failure_detected = false;

            errorEncountered = false;
            bool kakaduErrorEncountered = false;

            // Perform imaging work on all the files, in a try/catch
            try
            {
                if (Create_Derivative_Files(Package_Directory, TifFiles, BibID + ":" + VID, ParentLogId, processFolder))
                {
                    kakaduErrorEncountered = true;
                }

                // Were there three consecutive errors caught?
                if (consecutive_image_creation_error > 3)
                {
                    errorEncountered = true;
                }
            }
            catch (Exception ee)
            {
                // Add this error to the log
                OnErrorEncountered("Error encountered during image work on " + BibID + ":" + VID, ParentLogId, BibID + ":" + VID);
                OnErrorEncountered(ee.Message, ParentLogId, BibID + ":" + VID);
                errorEncountered = true;
            }

            // Add a warning if there were kakdu error
            if (kakaduErrorEncountered)
            {
                Kakadu_Failures++;
                OnErrorEncountered("WARNING: Error during JPEG2000 creation for " + BibID + ":" + VID, ParentLogId, BibID + ":" + VID);
            }

            // Delete the temporary folder
            // Was a temporary processing folder location given?  If so and it doesn't exist create it
            if (!String.IsNullOrEmpty(temp_folder))
            {
                try
                {
                    // Delete the temp folder
                    if ((Directory.Exists(temp_folder)) && (Directory.GetFiles(temp_folder).Length == 0))
                    {

                        Directory.Delete(temp_folder, true);
                    }
                }
                catch
                {
                    // No big whoop
                }
            }

            // Fire the process complete event
            if (!catastrophic_failure_detected)
            {
                OnProcessComplete();
                Thread.Sleep(2000);
            }
            else
            {
                OnErrorEncountered("ImageMagick Error Detected - Process Aborted", ParentLogId, BibID + ":" + VID);

                OnProcessComplete();
                Thread.Sleep(2000);
            }

            return errorEncountered;
        }

        private void OnNewProgress(int Value, int Max)
        {
            if (New_Progress != null)
            {
                New_Progress(Value, Value > Max ? Value : Max);
            }
        }

        private void OnNewTask(string NewMessage, long ParentLogID, string BibID_VID)
        {
            if (New_Task_String != null)
                New_Task_String(NewMessage, ParentLogID, BibID_VID);
        }

        private void OnErrorEncountered(string NewMessage, long ParentLogID, string BibID_VID)
        {
            if (Error_Encountered != null)
                Error_Encountered(NewMessage, ParentLogID, BibID_VID);
        }

        private void OnProcessComplete()
        {
            if (Process_Complete != null)
                Process_Complete(1, Kakadu_Failures);
        }

        #region Create Derivative Files

        private bool Create_Derivative_Files(string Directory, string[] TifFiles, string PackageName, long ParentLogId, string ProcessFolder)
        {
            bool kakadu_error = false;

            // Is the processing folder the same as the directory?
            bool useTemp = !Path.Equals(Directory, ProcessFolder);

            // Itereate through all the files in this volume
            int fileCtr = 1;
            int totalCount = TifFiles.Length;
            if (totalCount > 0)
            {
                OnNewTask("\t\tProcessing Images for " + PackageName, ParentLogId, PackageName);

                // Step through each TIF file
                foreach (string tifFile in TifFiles)
                {
                    // Get the basic file information
                    var tifFileInfo = new FileInfo(tifFile);
                    string fileName = tifFileInfo.Name;
                    string fileNameUpper = fileName.ToUpper();
                    if (fileNameUpper.IndexOf("_ARCHIVE") < 0)
                    {
                        string tiffNameSansExtension = tifFileInfo.Name.Replace(tifFileInfo.Extension, "");
                        string rootName = Path.Combine(Directory, tiffNameSansExtension);

                        // Add to log
                        OnNewTask("\t\t\tProcessing Image '" + fileName + "'", ParentLogId, PackageName);
                        OnNewProgress(fileCtr++, (totalCount + 1));


                        // Get the date for this file and verify thumbnail, jpeg, and jp2 exist
                        if ((((!File.Exists(rootName + ".jpg")) || (!File.Exists(rootName + "thm.jpg")))
                             || (File.GetLastWriteTime(rootName + ".jpg").CompareTo(File.GetLastWriteTime(tifFile)) < 0)) ||
                            ((!File.Exists(rootName + ".jp2")) || (File.GetLastWriteTime(rootName + ".jp2").CompareTo(File.GetLastWriteTime(tifFile)) < 0)))
                        {
                            // We'll do the processing on our local machine to avoid pulling the data from the SAN multiple times
                            string useFile = tifFile;

                            if (useTemp)
                            {
                                OnNewTask("\t\t\tUSING TEMP!", ParentLogId, PackageName);

                                string localTempFile = Path.Combine(temp_folder, "TEMP.tif");
                                try
                                {
                                    if (File.Exists(localTempFile))
                                    {
                                        File.Delete(localTempFile);
                                    }
                                    File.Copy(tifFile, localTempFile, true);
                                    useFile = localTempFile;
                                }
                                catch
                                {
                                    Thread.Sleep(2000);

                                    try
                                    {
                                        if (File.Exists(localTempFile))
                                        {
                                            File.Delete(localTempFile);
                                        }
                                        File.Copy(tifFile, localTempFile, true);
                                        useFile = localTempFile;
                                    }
                                    catch
                                    {
                                        // Okay.. I guess we won't use the temp spot

                                    }
                                }
                            }

                            // Process this file, as necessary
                            if (create_jpeg_images)
                                Image_Magick_Process_TIFF_File(useFile, tiffNameSansExtension, Directory, true, jpeg_width, jpeg_height, ParentLogId, PackageName);

                            // Create the JPEG2000
                            if (create_jpeg2000_images)
                                kakadu_error = !Create_JPEG2000(useFile, tiffNameSansExtension, Directory, ParentLogId, PackageName);
                        }
                    }
                }
            }

            return kakadu_error;
        }

        #endregion

        #region Cross-platform executable resolution

        /// <summary> Resolves a configured tool path (which may be the full path to the executable itself,
        /// or just the directory containing it) to an actual invocable executable path, using the correct
        /// per-OS executable name (e.g. "convert.exe" on Windows vs. "convert" on Linux/macOS). </summary>
        /// <param name="ConfiguredPathOrDirectory"> Configured path - either the full path to the executable, or its containing directory </param>
        /// <param name="ExecutableBaseName"> Base name of the executable, without any OS-specific extension (e.g. "convert", "kdu_expand") </param>
        /// <returns> Full path to the executable to invoke </returns>
        private static string Resolve_Executable(string ConfiguredPathOrDirectory, string ExecutableBaseName)
        {
            // If the configured value already points directly at an existing file, use it as-is
            if (File.Exists(ConfiguredPathOrDirectory))
                return ConfiguredPathOrDirectory;

            // Otherwise, treat the configured value as the containing directory and append the
            // correct platform executable name (Windows binaries carry a ".exe" extension; Linux/macOS don't)
            string exeName = OperatingSystem.IsWindows() ? ExecutableBaseName + ".exe" : ExecutableBaseName;
            return Path.Combine(ConfiguredPathOrDirectory, exeName);
        }

        #endregion

        #region ImageMagick all files

        /// <summary> Process this image via ImageMagick, to create the needed jpeg derivative(s) </summary>
        /// <param name="LocalTempFile"> Complete name (including directory) of the TIFF file to actually process, which is often in a temporary location </param>
        /// <param name="ThisTiffFile"> Name (excluding extension and directory) for the original TIFF file, to be used for naming of the derivatives </param>
        /// <param name="VolumeDirectory"> Directory where the derivatives should be created </param>
        /// <param name="MakeThumbnail"> Flag indicates whether a thumbnail image should be generated for this TIFF </param>
        /// <param name="Width"> Requested width limit of the resulting full-size jpeg image to create </param>
        /// <param name="Height"> Requested height limit of the resulting full-size jpeg image to create </param>
        /// <param name="ParentLogId"> Primary key to the parent log entery if this is performed by the builder </param>
        /// <param name="PackageName"> Name of the package this file belongs to ( BibID : VID )</param>
        public void Image_Magick_Process_TIFF_File(string LocalTempFile, string ThisTiffFile, string VolumeDirectory, bool MakeThumbnail, int Width, int Height, long ParentLogId, string PackageName)
        {
            // Get the full file name
            string rootName = Path.Combine(VolumeDirectory, ThisTiffFile);

            try
            {
                // Make a thumbnail image, if necessary
                if ((MakeThumbnail) && (thumbnail_height > 0) && (thumbnail_width > 0))
                {
                    // Save a 150 pixel wide JPEG
                    ImageMagick_Create_JPEG(LocalTempFile, rootName + "thm.jpg", thumbnail_width, thumbnail_height, ParentLogId, PackageName);
                }

                // Save a 630 pixel wide JPEG
                ImageMagick_Create_JPEG(LocalTempFile, rootName + ".jpg", Width, Height, ParentLogId, PackageName);

                if (catastrophic_failure_detected)
                {
                    return;
                }

                // Save a 315 pixel wide JPEG
                if (create_qc_images)
                {
                    ImageMagick_Create_JPEG(LocalTempFile, rootName + ".QC.jpg", 315, 500, ParentLogId, PackageName);
                }
            }
            catch (Exception ee)
            {
                OnErrorEncountered("Error caught during image derivative creation: " + ee.Message, ParentLogId, PackageName);
                consecutive_image_creation_error++;
            }
        }

        /// <summary> Use ImageMagick to create a JPEG derivative file </summary>
        /// <param name="Sourcefile"> Source file </param>
        /// <param name="Finalfile"> Final file</param>
        /// <param name="Width"> Width restriction for the resulting jpeg </param>
        /// <param name="Height"> Height restriction for the resulting jpeg</param>
        /// <param name="ParentLogId"> Primary key to the parent log entery if this is performed by the builder </param>
        /// <param name="PackageName"> Name of the package this file belongs to ( BibID : VID )</param>
        public void ImageMagick_Create_JPEG(string Sourcefile, string Finalfile, int Width, int Height, long ParentLogId, string PackageName)
        {
            try
            {
                // Start this process
                var convert = new Process{ StartInfo = { WindowStyle = ProcessWindowStyle.Minimized, CreateNoWindow = true, ErrorDialog = true, RedirectStandardError = true, UseShellExecute = false } };
                convert.StartInfo.FileName = Resolve_Executable(image_magick_path, "convert");

                // Several choices here on the build

                // For TIFFs, we will select [0], which fixes multi-page TIFFs
                // '-geometry' is an operator, not a setting, so it has to follow the input file it applies to -
                // IM7's magick.exe enforces this strictly ("no images found for operation") where legacy
                // convert.exe was more forgiving about it coming first.
                string extension = Path.GetExtension(Sourcefile).ToLower();
                if ((extension == ".tif") || (extension == ".tiff"))
                {
                    if ((Width > 1) && (Height > 1))
                        convert.StartInfo.Arguments = "\"" + Sourcefile + "\"[0] -geometry " + Width + "x" + Height + " \"" + Finalfile + "\"";
                    else
                        convert.StartInfo.Arguments = "\"" + Sourcefile + "\"[0] \"" + Finalfile + "\"";
                }
                else
                {
                    if ((Width > 1) && (Height > 1))
                        convert.StartInfo.Arguments = "\"" + Sourcefile + "\" -geometry " + Width + "x" + Height + " \"" + Finalfile + "\"";
                    else
                        convert.StartInfo.Arguments = "\"" + Sourcefile + "\" \"" + Finalfile + "\"";
                }

                // Start
                convert.Start();

                // Check for any error
                StreamReader readError = convert.StandardError;
                string error = readError.ReadToEnd();

                // Make sure it is complete
                convert.WaitForExit();
                convert.Dispose();

                // If the final file did not appear, there was a problem
                if (!File.Exists(Finalfile))
                {
                    if (error.Length > 0)
                    {
                        // Image Magick did not function!
                        //      Tools.Forms.ErrorMessageBox.Show("Error encountered during ImageMagick execution; no JPEG created!\n\n" + error , MessageProvider_Gateway.ImageMagick_Error_Title, new ApplicationException("Attempted to execute command:\n\t" + command));
                        if (!first_jpeg_successfully_created)
                        {
                            catastrophic_failure_detected = true;
                        }
                        OnErrorEncountered("Error encountered during ImageMagick execution; no JPEG created!", ParentLogId, PackageName);
                        OnErrorEncountered(error, ParentLogId, PackageName);
                        consecutive_image_creation_error++;
                        errorEncountered = true;
                        Kakadu_Failures++;
                    }
                    else
                    {
                        if (!first_jpeg_successfully_created)
                        {
                            catastrophic_failure_detected = true;
                        }
                        OnErrorEncountered("No error discovered during ImageMagick execution, but no JPEG was created either!", ParentLogId, PackageName);

                        consecutive_image_creation_error++;
                        errorEncountered = true;
                        Kakadu_Failures++;
                    }
                }
                else
                {
                    if (!first_jpeg_successfully_created)
                        first_jpeg_successfully_created = true;
                    consecutive_image_creation_error = 0;
                }
            }
            catch
            {
                consecutive_image_creation_error++;
                errorEncountered = true;
                Kakadu_Failures++;
            }
        }

        #endregion

        #region Create TIFF file from a JPEG

        /// <summary> Use ImageMagick to create a TIFF file, most likely from a JPEG file </summary>
        /// <param name="Image_Magick_Path"> path for the image magick executable </param>
        /// <param name="Sourcefile"> Source file </param>
        /// <param name="Finalfile"> Final file</param>
        public static bool ImageMagick_Create_TIFF(string Image_Magick_Path, string Sourcefile, string Finalfile)
        {
            try
            {
                // Start this process
                using (var convert = new Process{ StartInfo = { WindowStyle = ProcessWindowStyle.Minimized, CreateNoWindow = true, ErrorDialog = true, RedirectStandardError = true, UseShellExecute = false } })
                {
                    convert.StartInfo.FileName = Resolve_Executable(Image_Magick_Path, "convert");

                    // For TIFFs, we will select [0], which fixes multi-page TIFFs
                    convert.StartInfo.Arguments = "\"" + Sourcefile + "\" \"" + Finalfile + "\"";

                    // Start
                    convert.Start();

                    // Check for any error
                    StreamReader readError = convert.StandardError;
                    string error = readError.ReadToEnd();

                    // Make sure it is complete
                    convert.WaitForExit();
                    convert.Dispose();
                }

                // If the final file did not appear, there was a problem
                if (!File.Exists(Finalfile))
                {
                    return false;
                }
                else
                {
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary> Use ImageMagick to determine the pixel dimensions of an image file, without
        /// requiring System.Drawing.Common (which is Windows-only) </summary>
        /// <param name="Image_Magick_Path"> path for the image magick executable </param>
        /// <param name="Sourcefile"> Source file </param>
        /// <param name="Width"> Pixel width read from the file, or 0 if it could not be determined </param>
        /// <param name="Height"> Pixel height read from the file, or 0 if it could not be determined </param>
        /// <returns> TRUE if the dimensions were successfully read, otherwise FALSE </returns>
        public static bool ImageMagick_Get_Dimensions(string Image_Magick_Path, string Sourcefile, out int Width, out int Height)
        {
            Width = 0;
            Height = 0;

            try
            {
                using (var identify = new Process{ StartInfo = { WindowStyle = ProcessWindowStyle.Minimized, CreateNoWindow = true, ErrorDialog = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } })
                {
                    identify.StartInfo.FileName = Resolve_Executable(Image_Magick_Path, "magick"); ;

                    // -ping avoids decoding the full image, just enough to read the header dimensions
                    identify.StartInfo.Arguments = "-ping \"" + Sourcefile + "\"[0] -format \"%wx%h\" info:"; ;

                    identify.Start();

                    string output = identify.StandardOutput.ReadToEnd();
                    string error = identify.StandardError.ReadToEnd();

                    identify.WaitForExit();

                    string[] parts = output.Trim().Split('x');
                    if (parts.Length == 2)
                        return Int32.TryParse(parts[0], out Width) && Int32.TryParse(parts[1], out Height);
                }
            }
            catch 
            {
                // Fall through to failure return below
            }

            return false;
        }

        #endregion

        #region Create TIFF file from a JPEG2000

        /// <summary> Decodes a JPEG2000 into a TIFF - prefers Kakadu's decoder (kdu_expand) if
        /// present alongside the configured Kakadu path, since it's the higher-quality/more robust
        /// decoder for large archival JPEG2000s; falls back to ImageMagick (which can usually also
        /// decode JP2, just less reliably for very large files) if kdu_expand isn't installed
        /// or the Kakadu attempt fails. </summary>
        /// <param name="SourceJp2File"> Complete name (including directory) of the JPEG2000 file to decode </param>
        /// <param name="DestinationTiffFile"> Complete name (including directory) of the resulting TIFF file </param>
        /// <param name="ParentLogId"> Primary key to the parent log entery if this is performed by the builder </param>
        /// <param name="PackageName"> Name of the package this file belongs to ( BibID : VID )</param>
        /// <returns>TRUE if successful, otherwise FALSE</returns>
        public bool Create_TIFF_From_JPEG2000(string SourceJp2File, string DestinationTiffFile, long ParentLogId, string PackageName)
        {
            string kdu_expand_exe = Resolve_Executable(kakadu_path, "kdu_expand");

            if (File.Exists(kdu_expand_exe))
            {
                if (Kakadu_Expand_JPEG2000(kdu_expand_exe, SourceJp2File, DestinationTiffFile, ParentLogId, PackageName))
                    return true;

                OnErrorEncountered("WARNING: kdu_expand failed decoding '" + SourceJp2File + "'; falling back to ImageMagick", ParentLogId, PackageName);
            }
            else
            {
                OnErrorEncountered("WARNING: kdu_expand not found at '" + kdu_expand_exe + "'; falling back to ImageMagick for JPEG2000 decoding", ParentLogId, PackageName);
            }

            return ImageMagick_Create_TIFF(image_magick_path, SourceJp2File, DestinationTiffFile);
        }

        private bool Kakadu_Expand_JPEG2000(string Kdu_Expand_Exe, string Sourcefile, string Finalfile, long ParentLogId, string PackageName)
        {
            bool returnVal = true;

            var expand = new Process{
                StartInfo = { WindowStyle = ProcessWindowStyle.Minimized, CreateNoWindow = true, ErrorDialog = true, RedirectStandardError = true, UseShellExecute = false, FileName = Kdu_Expand_Exe, Arguments = " -i \"" + Sourcefile + "\" -o \"" + Finalfile + "\"" }
            };

            expand.Start();

            // Check for any error
            StreamReader readError = expand.StandardError;
            string error = readError.ReadToEnd();

            // Make sure it is complete
            expand.WaitForExit();
            expand.Dispose();

            if (!File.Exists(Finalfile))
            {
                returnVal = false;
                if (error.Length > 0)
                    OnErrorEncountered("ERROR: " + error, ParentLogId, PackageName);
            }
            else if (error.Length > 0)
            {
                OnErrorEncountered("WARNING: " + error, ParentLogId, PackageName);
            }

            return returnVal;
        }

        #endregion

        #region Create JPEG2000 Files

        /// <summary> Creates a JPEG2000 derivative service file, according to NDNP specs, for display 
        /// within a SobekCM library </summary>
        /// <param name="SourceFileName"> Complete name (including directory) of the TIFF file to actually process, which is often in a temporary location </param>
        /// <param name="DestinationFilename"> Name of the resulting JPEG2000 file </param>
        /// <param name="Directory"> Directory where the resulting JPEG2000 should be created ( usually the directory for the volume )</param>
        /// <param name="ParentLogId"> Primary key to the parent log entery if this is performed by the builder </param>
        /// <param name="PackageName"> Name of the package this file belongs to ( BibID : VID )</param>
        /// <returns>TRUE if successful, otherwise FALSE</returns>
        public bool Create_JPEG2000(string SourceFileName, string DestinationFilename, string Directory, long ParentLogId, string PackageName)
        {
            bool returnVal = true;
            string full_destination_name = Path.Combine(Directory, DestinationFilename);

            if ((!File.Exists(full_destination_name)) || (File.GetLastWriteTime(full_destination_name).CompareTo(File.GetLastWriteTime(SourceFileName)) < 0))
            {
                // Kakadu when it is installed beside the Builder; else OpenJPEG, when the Builder's configuration names it
                if ((!File.Exists(Resolve_Executable(kakadu_path, "kdu_compress_libtiff"))) && (!String.IsNullOrEmpty(OpenJpeg_Executable)) && (File.Exists(OpenJpeg_Executable)))
                    returnVal = OpenJpeg_Create_JPEG2000(SourceFileName, full_destination_name, ParentLogId, PackageName);
                else
                    returnVal = Kakadu_Create_JPEG2000(SourceFileName, full_destination_name, ParentLogId, PackageName);
            }

            return returnVal;
        }

        /// <summary> OpenJPEG's encoder ( opj_compress ), used for JPEG2000s when Kakadu isn't installed beside the Builder </summary>
        /// <remarks> Set from &lt;OpenJpeg_Executable&gt; in the Builder's sobekcm.config ( e.g. /usr/bin/opj_compress, Debian's
        /// libopenjp2-tools ).  Process-wide: one Builder, one machine. </remarks>
        public static string OpenJpeg_Executable { get; set; }

        /// <summary> The layers Kakadu is asked for, in bits per pixel ( best first ).  OpenJPEG is given the same layers as
        /// compression ratios, which depend on the image's own bits per pixel. </summary>
        private static readonly double[] JPEG2000_LAYER_RATES = { 1.0, 0.84, 0.7, 0.6, 0.5, 0.4, 0.35, 0.3, 0.25, 0.21, 0.18, 0.15, 0.125, 0.1, 0.088, 0.075, 0.0625, 0.05, 0.04419, 0.03716, 0.03125, 0.025, 0.0221, 0.01858, 0.015625 };

        /// <summary> Creates a JPEG2000 with OpenJPEG, laid out as the Kakadu one: the same 25 quality layers, 6 wavelet
        /// levels ( 7 resolutions ), 1024 x 1024 tiles, RLCP order, 64 x 64 code blocks, the irreversible ( lossy ) wavelet </summary>
        /// <remarks> opj_compress reads TIFF, PNG and BMP itself.  Anything else ( a JPEG, a GIF ), or a TIFF it can't read
        /// ( CMYK, an unusual bit depth ), is first made into a plain 8-bit TIFF by ImageMagick in the temporary folder. </remarks>
        private bool OpenJpeg_Create_JPEG2000(string Sourcefile, string Finalfile, long ParentLogId, string PackageName)
        {
            string extension = Path.GetExtension(Sourcefile).ToLowerInvariant();
            bool readable = (extension == ".tif") || (extension == ".tiff") || (extension == ".png") || (extension == ".bmp");

            string error = String.Empty;
            if (readable)
            {
                if (OpenJpeg_Encode(Sourcefile, Finalfile, out error))
                    return true;
            }

            // Through ImageMagick: the first page or frame, 8 bits a sample, uncompressed
            string temp = Path.Combine(Path.GetTempPath(), "sobek-opj-" + Guid.NewGuid().ToString("N") + ".tif");
            try
            {
                if (!ImageMagick_Run(image_magick_path, "\"" + Sourcefile + "\"[0] -depth 8 -compress none \"" + temp + "\"", temp))
                {
                    OnErrorEncountered("ERROR: ImageMagick couldn't prepare '" + Path.GetFileName(Sourcefile) + "' for OpenJPEG" + (error.Length > 0 ? " ( opj_compress: " + error.Trim() + " )" : String.Empty), ParentLogId, PackageName);
                    return false;
                }
                if (OpenJpeg_Encode(temp, Finalfile, out string tempError))
                    return true;

                OnErrorEncountered("ERROR: opj_compress did not produce a JPEG2000 for '" + Path.GetFileName(Sourcefile) + "'" + (tempError.Length > 0 ? ": " + tempError.Trim() : String.Empty), ParentLogId, PackageName);
                return false;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { /* the temporary folder is cleared in time anyway */ }
            }
        }

        /// <summary> Runs opj_compress on a file it can read; TRUE when a non-empty JPEG2000 came out </summary>
        private static bool OpenJpeg_Encode(string Sourcefile, string Finalfile, out string Error)
        {
            // OpenJPEG takes compression ratios against the uncompressed image, so the same bits per pixel as Kakadu's
            // layers are this image's bits per pixel divided by each rate, worst layer first
            int bits = Image_Bits_Per_Pixel(Sourcefile);
            var ratios = new List<string>();
            for (int i = JPEG2000_LAYER_RATES.Length - 1; i >= 0; i--)
                ratios.Add(Math.Max(1.0, bits / JPEG2000_LAYER_RATES[i]).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));

            try { if (File.Exists(Finalfile)) File.Delete(Finalfile); } catch { /* replaced below anyway */ }

            using (var encode = new Process
            {
                StartInfo = { WindowStyle = ProcessWindowStyle.Minimized, CreateNoWindow = true, ErrorDialog = false, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false,
                    FileName = OpenJpeg_Executable,
                    Arguments = "-i \"" + Sourcefile + "\" -o \"" + Finalfile + "\" -r " + String.Join(",", ratios) + " -I -n 7 -t 1024,1024 -p RLCP -b 64,64" }
            })
            {
                encode.Start();
                // Both read to the end ( opj_compress writes its progress to stdout ), so neither pipe fills and blocks it
                var output = encode.StandardOutput.ReadToEndAsync();
                Error = encode.StandardError.ReadToEnd();
                output.Wait();
                encode.WaitForExit();
            }

            var finalFileInfo = new FileInfo(Finalfile);
            return finalFileInfo.Exists && (finalFileInfo.Length > 0);
        }

        /// <summary> Runs ImageMagick with the arguments given; TRUE when the file it was to make is there </summary>
        private static bool ImageMagick_Run(string Image_Magick_Path, string Arguments, string Expected_File)
        {
            try
            {
                using (var convert = new Process { StartInfo = { WindowStyle = ProcessWindowStyle.Minimized, CreateNoWindow = true, ErrorDialog = false, RedirectStandardError = true, UseShellExecute = false, FileName = Resolve_Executable(Image_Magick_Path, "convert"), Arguments = Arguments } })
                {
                    convert.Start();
                    convert.StandardError.ReadToEnd();
                    convert.WaitForExit();
                }
                return File.Exists(Expected_File) && (new FileInfo(Expected_File).Length > 0);
            }
            catch
            {
                return false;
            }
        }

        /// <summary> The bits per pixel of a TIFF ( its first image ) or PNG, from its header: every sample's bits added
        /// together ( 24 for 8-bit colour, 8 for 8-bit grey, 48 for 16-bit colour ).  24 when it can't be read. </summary>
        private static int Image_Bits_Per_Pixel(string File_Name)
        {
            const int DEFAULT = 24;
            try
            {
                using FileStream stream = File.OpenRead(File_Name);
                using var reader = new BinaryReader(stream);
                byte[] start = reader.ReadBytes(8);
                if (start.Length < 8)
                    return DEFAULT;

                // PNG: the IHDR chunk follows the signature; bit depth at 24, colour type at 25
                if ((start[0] == 0x89) && (start[1] == (byte)'P') && (start[2] == (byte)'N') && (start[3] == (byte)'G'))
                {
                    stream.Position = 24;
                    int depth = stream.ReadByte(), colourType = stream.ReadByte();
                    int channels = colourType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 3 };
                    return (depth > 0) ? depth * channels : DEFAULT;
                }

                // TIFF ( not BigTIFF ): II or MM, 42, then the first directory
                bool little = (start[0] == (byte)'I') && (start[1] == (byte)'I');
                bool big = (start[0] == (byte)'M') && (start[1] == (byte)'M');
                if ((!little) && (!big))
                    return DEFAULT;
                ushort U16(byte[] b, int at) => little ? (ushort)(b[at] | (b[at + 1] << 8)) : (ushort)((b[at] << 8) | b[at + 1]);
                uint U32(byte[] b, int at) => little ? (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)) : (uint)((b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3]);
                if (U16(start, 2) != 42)
                    return DEFAULT;

                stream.Position = U32(start, 4);
                byte[] countBytes = reader.ReadBytes(2);
                if (countBytes.Length < 2)
                    return DEFAULT;
                int entries = U16(countBytes, 0);
                byte[] directory = reader.ReadBytes(entries * 12);

                int samplesPerPixel = 1, bitsPerSample = 1;
                for (int i = 0; i + 12 <= directory.Length; i += 12)
                {
                    int tag = U16(directory, i);
                    // Both are SHORTs; with one value it sits in the entry itself ( BitsPerSample's later values are the
                    // same in practice, so the first is enough )
                    if (tag == 258)
                    {
                        uint count = U32(directory, i + 4);
                        if (count <= 2)
                            bitsPerSample = U16(directory, i + 8);
                        else
                        {
                            long back = stream.Position;
                            stream.Position = U32(directory, i + 8);
                            byte[] first = reader.ReadBytes(2);
                            stream.Position = back;
                            if (first.Length == 2)
                                bitsPerSample = U16(first, 0);
                        }
                    }
                    else if (tag == 277)
                        samplesPerPixel = U16(directory, i + 8);
                }
                int bits = samplesPerPixel * bitsPerSample;
                return (bits > 0) && (bits <= 128) ? bits : DEFAULT;
            }
            catch
            {
                return DEFAULT;
            }
        }


        private bool Kakadu_Create_JPEG2000(string Sourcefile, string Finalfile, long ParentLogId, string PackageName)
        {
            // Start this process
            var convert = new Process{
                StartInfo = { WindowStyle = ProcessWindowStyle.Minimized, CreateNoWindow = true, ErrorDialog = true, RedirectStandardError = true, UseShellExecute = false, FileName = Resolve_Executable(kakadu_path, "kdu_compress_libtiff"), Arguments = " -i \"" + Sourcefile + "\" -o \"" + Finalfile + "\" -rate 1.0,0.84,0.7,0.6,0.5,0.4,0.35,0.3,0.25,0.21,0.18,0.15,0.125,0.1,0.088,0.075,0.0625,0.05,0.04419,0.03716,0.03125,0.025,0.0221,0.01858,0.015625 Clevels=6 Stiles={1024,1024} Corder=RLCP Cblk={64,64} Sprofile=PROFILE1" }
            };

            convert.Start();

            // Check for any error
            StreamReader readError = convert.StandardError;
            string error = readError.ReadToEnd();

            // Make sure it is complete
            convert.WaitForExit();
            convert.Dispose();

            // Success is determined by whether a real (non-empty) JPEG2000 was actually produced, not by
            // whether Kakadu wrote anything to stderr - kdu_compress_libtiff (which reads the source TIFF via
            // libtiff) also uses stderr for benign libtiff warnings, e.g. private/proprietary TIFF tags it
            // doesn't recognize, which would otherwise get counted as a Kakadu failure despite succeeding.
            var finalFileInfo = new FileInfo(Finalfile);
            bool succeeded = finalFileInfo.Exists && finalFileInfo.Length > 0;

            if (error.Length > 0)
            {
                OnErrorEncountered(succeeded ? Summarize_JPEG2000_Warning(error, Sourcefile) : "ERROR: " + error, ParentLogId, PackageName);
            }
            else if (!succeeded)
            {
                OnErrorEncountered("ERROR: kdu_compress_libtiff did not produce a JPEG2000 file", ParentLogId, PackageName);
            }

            return succeeded;
        }

        /// <summary> Condenses kdu_compress_libtiff's stderr output into a single line when every line is just
        /// a libtiff "unknown field with tag" warning (benign - proprietary/private TIFF tags libtiff doesn't
        /// recognize) - the per-tag detail and repeated (often long, UNC) source path aren't useful once we
        /// already know which file produced it. Anything else in the output is left exactly as Kakadu wrote it. </summary>
        private static string Summarize_JPEG2000_Warning(string Error, string Sourcefile)
        {
            string[] lines = Error.Replace("\r\n", "\n").Split('\n');
            bool sawContentLine = false;
            bool allUnknownField = true;

            foreach (string line in lines)
            {
                if (line.Trim().Length == 0)
                    continue;

                sawContentLine = true;
                if (line.IndexOf("unknown field with tag", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    allUnknownField = false;
                    break;
                }
            }

            if (sawContentLine && allUnknownField)
                return "WARNING: TIFFReadDirectory: " + Path.GetFileName(Sourcefile) + " had some unknown fields but final file was created";

            return "WARNING: " + Error;
        }

        #endregion

        #region Code for moving necessary files to the TIVOLI drop box

        //public void check_tivoli_backup_and_archive_necessary_files(string BibID, string VID, string Source_Directory, string Tivoli_Directory)
        //{
        //    // Create the destination folder
        //    string destination_bib_folder = Tivoli_Directory + BibID;
        //    string destination_item_folder = destination_bib_folder + "\\" + VID;

        //    // Possible old destination folder
        //    string possible_old_destination_folder = BibID.Substring(0, 2) + "\\" + BibID.Substring(2, 2) + "\\" + BibID.Substring(4, 2) + "\\" + BibID.Substring(6, 2) + "\\" + BibID.Substring(8) + "\\" + VID;

        //    // Get the list of files in the database currently
        //    DataTable archived_files = SobekCM.Resource_Object.Database.SobekCM_Database.Tivoli_Get_Archived_Files(BibID, VID);

        //    // Get the file count
        //    int total_file_count = get_count_recurse_through_item_folder(Source_Directory, BibID + "\\" + VID, possible_old_destination_folder, archived_files);

        //    // Recurse through all the folders
        //    recurse_through_item_folder(total_file_count, 0, Source_Directory, BibID + "\\" + VID, possible_old_destination_folder, archived_files);
        //}

        //private int get_count_recurse_through_item_folder(string item_source_folder, string item_destination_folder, string possible_old_destination_folder, DataTable archived_files)
        //{
        //    int return_value = 0;
        //    string[] files = Directory.GetFiles(item_source_folder);
        //    string complete_destination_folder = DLC.Tools.Settings.DLC_UserSettings.Tivoli_Dropbox_Directory + item_destination_folder;
        //    foreach (string thisFile in files)
        //    {
        //        FileInfo thisFileInfo = new FileInfo(thisFile);
        //        bool previously_archived_identical = false;
        //        bool previously_archived = false;
        //        if (archived_files != null)
        //        {
        //            DataRow[] select = archived_files.Select("FileName='" + thisFileInfo.Name + "' and Folder='" + item_destination_folder + "'");
        //            DataRow[] old_select = archived_files.Select("FileName='" + thisFileInfo.Name + "' and Folder='" + possible_old_destination_folder + "'");
        //            if ((select.Length > 0) || (old_select.Length > 0))
        //            {
        //                previously_archived = true;
        //                if ((select.Length > 0) && (select[0]["Size"].ToString() == thisFileInfo.Length.ToString()) && (select[0]["LastWriteDate"].ToString() == thisFileInfo.LastWriteTime.ToString()))
        //                {
        //                    previously_archived_identical = true;
        //                }
        //                if ((old_select.Length > 0) && (old_select[0]["Size"].ToString() == thisFileInfo.Length.ToString()) && (old_select[0]["LastWriteDate"].ToString() == thisFileInfo.LastWriteTime.ToString()))
        //                {
        //                    previously_archived_identical = true;
        //                }
        //            }
        //        }

        //        if (!previously_archived_identical)
        //        {
        //            return_value++;
        //        }
        //    }

        //    string[] dirs = Directory.GetDirectories(item_source_folder);
        //    foreach (string subDir in dirs)
        //    {
        //        DirectoryInfo thisDirInfo = new DirectoryInfo(subDir);
        //        return_value += get_count_recurse_through_item_folder(item_source_folder + "\\" + thisDirInfo.Name, item_destination_folder + "\\" + thisDirInfo.Name, possible_old_destination_folder + "\\" + thisDirInfo.Name, archived_files);
        //    }

        //    return return_value;
        //}

        //private int recurse_through_item_folder(int total_file_count, int current_file_count, string item_source_folder, string item_destination_folder, string possible_old_destination_folder, DataTable archived_files)
        //{
        //    string[] files = Directory.GetFiles(item_source_folder);
        //    string complete_destination_folder = DLC.Tools.Settings.DLC_UserSettings.Tivoli_Dropbox_Directory + item_destination_folder;
        //    foreach (string thisFile in files)
        //    {
        //        FileInfo thisFileInfo = new FileInfo(thisFile);
        //        bool previously_archived_identical = false;
        //        bool previously_archived = false;
        //        if (archived_files != null)
        //        {
        //            DataRow[] select = archived_files.Select("FileName='" + thisFileInfo.Name + "' and Folder='" + item_destination_folder + "'");
        //            DataRow[] old_select = archived_files.Select("FileName='" + thisFileInfo.Name + "' and Folder='" + possible_old_destination_folder + "'");
        //            if ((select.Length > 0) || (old_select.Length > 0))
        //            {
        //                previously_archived = true;
        //                if ((select.Length > 0) && (select[0]["Size"].ToString() == thisFileInfo.Length.ToString()) && (select[0]["LastWriteDate"].ToString() == thisFileInfo.LastWriteTime.ToString()))
        //                {
        //                    previously_archived_identical = true;
        //                }
        //                if ((old_select.Length > 0) && (old_select[0]["Size"].ToString() == thisFileInfo.Length.ToString()) && (old_select[0]["LastWriteDate"].ToString() == thisFileInfo.LastWriteTime.ToString()))
        //                {
        //                    previously_archived_identical = true;
        //                }
        //            }
        //        }

        //        if (!previously_archived_identical)
        //        {
        //            // Determine the name to archive under?
        //            string new_name = complete_destination_folder + "\\" + thisFileInfo.Name;


        //            if (!Directory.Exists(complete_destination_folder))
        //            {
        //                Directory.CreateDirectory(complete_destination_folder);
        //            }

        //            OnNewProgress(current_file_count++, total_file_count);
        //            OnNewTask(String.Format(tivoli_message, thisFileInfo.Name), false);

        //            if (!File.Exists(new_name))
        //            {
        //                File.Copy(thisFile, new_name, true);
        //            }
        //            else
        //            {
        //                FileInfo previousFileInfo = new FileInfo(new_name);
        //                if ((previousFileInfo.Length != thisFileInfo.Length) || (previousFileInfo.LastWriteTime != thisFileInfo.LastWriteTime))
        //                {
        //                    File.Copy(thisFile, new_name, true);
        //                }
        //            }
        //        }
        //    }

        //    string[] dirs = Directory.GetDirectories(item_source_folder);
        //    foreach (string subDir in dirs)
        //    {
        //        DirectoryInfo thisDirInfo = new DirectoryInfo(subDir);
        //        current_file_count = recurse_through_item_folder(total_file_count, current_file_count, item_source_folder + "\\" + thisDirInfo.Name, item_destination_folder + "\\" + thisDirInfo.Name, possible_old_destination_folder + "\\" + thisDirInfo.Name, archived_files);
        //    }

        //    return current_file_count;
        //}

        #endregion
    }
}