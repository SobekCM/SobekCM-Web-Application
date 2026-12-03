#region Using directives

using NetVips;
using System;
using System.IO;

#endregion

namespace SobekCM.Library.Helpers
{
    /// <summary> Makes the display JPEG and thumbnail for uploaded page images, so a new item has something to show
    /// before the Builder runs </summary>
    /// <remarks> Replaces the System.Drawing code the upload screens used, which only worked on Windows.  Made with libvips
    /// ( NetVips ), the same on Windows and Linux: each image is read once, front to back, and only the small display image is
    /// held in memory, so a large TIFF never sits whole in memory ( measured in 6.0: about twice as fast as System.Drawing,
    /// at about 40% of its memory ).  Ported from SobekCM 6.0. </remarks>
    public static class Page_Image_Derivatives
    {
        /// <summary> Largest thumbnail width </summary>
        public const int THUMBNAIL_WIDTH = 150;

        /// <summary> Largest thumbnail height </summary>
        public const int THUMBNAIL_HEIGHT = 400;

        /// <summary> Quality of the JPEGs made </summary>
        private const int JPEG_QUALITY = 85;

        /// <summary> White, for flattening a transparent image onto, as JPEG has no transparency </summary>
        private static readonly double[] WHITE = { 255, 255, 255 };

        static Page_Image_Derivatives()
        {
            // libvips keeps nothing between images ( every caller makes a file once and is done with it )
            Cache.Max = 0;
            Cache.MaxFiles = 0;
            Cache.MaxMem = 0;
        }

        /// <summary> Makes a page image's display JPEG and/or thumbnail, whichever is missing </summary>
        /// <param name="Source"> The page image ( TIFF, JPEG, PNG, ... ) </param>
        /// <param name="Jpeg"> Display JPEG to make, or NULL for none </param>
        /// <param name="Thumbnail"> Thumbnail to make, or NULL for none </param>
        /// <param name="JpegWidth"> Largest width of the display JPEG </param>
        /// <param name="JpegHeight"> Largest height of the display JPEG </param>
        /// <returns> TRUE unless the image couldn't be read or written ( then it is left for the Builder ) </returns>
        public static bool Make_Jpeg_And_Thumbnail(string Source, string Jpeg, string Thumbnail, int JpegWidth, int JpegHeight)
        {
            bool needJpeg = (!String.IsNullOrEmpty(Jpeg)) && (!File.Exists(Jpeg));
            bool needThumbnail = (!String.IsNullOrEmpty(Thumbnail)) && (!File.Exists(Thumbnail));
            if ((!needJpeg) && (!needThumbnail))
                return true;

            int width = JpegWidth > 0 ? JpegWidth : 630;
            int height = JpegHeight > 0 ? JpegHeight : 1000;
            try
            {
                if (!needJpeg)
                    return Make_Thumbnail(Source, Thumbnail);

                // Read once, front to back ( a streamed image can't be read twice, so the small result is copied to memory )
                using (Image streamed = Image.Thumbnail(Source, width, height: height, size: Enums.Size.Down))
                using (Image display = for_jpeg(streamed))
                {
                    save_jpeg(display, Jpeg);
                    if (needThumbnail)
                    {
                        using (Image small = display.ThumbnailImage(THUMBNAIL_WIDTH, height: THUMBNAIL_HEIGHT, size: Enums.Size.Down))
                            save_jpeg(small, Thumbnail);
                    }
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary> Makes a page image's thumbnail ( within <see cref="THUMBNAIL_WIDTH"/> x <see cref="THUMBNAIL_HEIGHT"/> ) </summary>
        /// <param name="Source"> The page image </param>
        /// <param name="Thumbnail"> Thumbnail file to write </param>
        /// <returns> TRUE unless the image couldn't be read or written </returns>
        public static bool Make_Thumbnail(string Source, string Thumbnail)
        {
            try
            {
                using (Image streamed = Image.Thumbnail(Source, THUMBNAIL_WIDTH, height: THUMBNAIL_HEIGHT, size: Enums.Size.Down))
                using (Image small = for_jpeg(streamed))
                    save_jpeg(small, Thumbnail);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary> Saves an image as a ( LZW compressed ) TIFF, as the page image upload does for a JPEG too large to show </summary>
        /// <param name="Source"> The image </param>
        /// <param name="Tiff"> TIFF file to write </param>
        public static void Make_Tiff(string Source, string Tiff)
        {
            using (Image image = Image.NewFromFile(Source, access: Enums.Access.Sequential))
                image.Tiffsave(Tiff, compression: Enums.ForeignTiffCompression.Lzw);
        }

        /// <summary> A copy of an image ready to be saved as a JPEG, held in memory: transparency flattened onto white, and
        /// anything but 8-bit sRGB or grey ( CMYK, 16-bit ) converted to sRGB </summary>
        private static Image for_jpeg(Image Source)
        {
            Image image = Source.HasAlpha() ? Source.Flatten(background: WHITE) : Source.Copy();
            if ((image.Interpretation != Enums.Interpretation.Srgb) && (image.Interpretation != Enums.Interpretation.Bw))
            {
                Image converted = image.Colourspace(Enums.Interpretation.Srgb);
                image.Dispose();
                image = converted;
            }
            if (image.Format != Enums.BandFormat.Uchar)
            {
                Image cast = image.Cast(Enums.BandFormat.Uchar);
                image.Dispose();
                image = cast;
            }
            Image inMemory = image.CopyMemory();
            image.Dispose();
            return inMemory;
        }

        /// <summary> Saves an image as a JPEG at <see cref="JPEG_QUALITY"/>, without its metadata </summary>
        private static void save_jpeg(Image Image, string FileName)
        {
            Image.Jpegsave(FileName, q: JPEG_QUALITY, keep: Enums.ForeignKeep.None);
        }
    }
}
