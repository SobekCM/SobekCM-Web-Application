#region Using directives

using System;
using System.IO;

#endregion

namespace SobekCM.Tools
{
    /// <summary> Reads an image's width and height from its header ( PNG, GIF, JPEG, WebP and BMP ), without loading the image
    /// or needing an imaging library, so it works the same on Windows and Linux </summary>
    /// <remarks> Took the place of System.Drawing ( Windows only ) wherever only an image's size was wanted, 2026-11-30. </remarks>
    public static class Image_Size
    {
        /// <summary> Reads an image file's width and height </summary>
        /// <param name="File_Path"> The image file </param>
        /// <param name="Width"> Width in pixels, or 0 if unknown </param>
        /// <param name="Height"> Height in pixels, or 0 if unknown </param>
        /// <returns> TRUE if the size was read </returns>
        public static bool Read(string File_Path, out int Width, out int Height)
        {
            Width = Height = 0;
            try
            {
                if (!File.Exists(File_Path))
                    return false;

                using (FileStream stream = File.OpenRead(File_Path))
                    return Read(stream, out Width, out Height);
            }
            catch
            {
                Width = Height = 0;
                return false;
            }
        }

        /// <summary> Reads an image's width and height from a stream positioned at its start </summary>
        /// <param name="Stream"> The image ( it must be seekable for a JPEG ) </param>
        /// <param name="Width"> Width in pixels, or 0 if unknown </param>
        /// <param name="Height"> Height in pixels, or 0 if unknown </param>
        /// <returns> TRUE if the size was read </returns>
        public static bool Read(Stream Stream, out int Width, out int Height)
        {
            Width = Height = 0;
            try
            {
                var header = new byte[30];
                int read = read_fully(Stream, header);
                if (read < 26)
                    return false;

                // PNG: the IHDR chunk's width and height, big-endian
                if ((header[0] == 0x89) && (header[1] == 'P') && (header[2] == 'N') && (header[3] == 'G'))
                {
                    Width = big_endian_32(header, 16);
                    Height = big_endian_32(header, 20);
                }

                // GIF: the logical screen's width and height, little-endian
                else if ((header[0] == 'G') && (header[1] == 'I') && (header[2] == 'F'))
                {
                    Width = header[6] | (header[7] << 8);
                    Height = header[8] | (header[9] << 8);
                }

                // BMP: the info header's width and height, little-endian ( the height is negative for a top-down image )
                else if ((header[0] == 'B') && (header[1] == 'M'))
                {
                    int infoSize = little_endian_32(header, 14);
                    if (infoSize == 12)
                    {
                        Width = header[18] | (header[19] << 8);
                        Height = header[20] | (header[21] << 8);
                    }
                    else
                    {
                        Width = little_endian_32(header, 18);
                        Height = Math.Abs(little_endian_32(header, 22));
                    }
                }

                // WebP: lossy ( VP8 ), lossless ( VP8L ) or extended ( VP8X )
                else if ((read >= 30) && (header[0] == 'R') && (header[1] == 'I') && (header[2] == 'F') && (header[3] == 'F') && (header[8] == 'W') && (header[9] == 'E') && (header[10] == 'B') && (header[11] == 'P'))
                {
                    if ((header[12] == 'V') && (header[13] == 'P') && (header[14] == '8') && (header[15] == ' '))
                    {
                        Width = (header[26] | (header[27] << 8)) & 0x3FFF;
                        Height = (header[28] | (header[29] << 8)) & 0x3FFF;
                    }
                    else if ((header[12] == 'V') && (header[13] == 'P') && (header[14] == '8') && (header[15] == 'L'))
                    {
                        int bits = header[21] | (header[22] << 8) | (header[23] << 16) | (header[24] << 24);
                        Width = (bits & 0x3FFF) + 1;
                        Height = ((bits >> 14) & 0x3FFF) + 1;
                    }
                    else if ((header[12] == 'V') && (header[13] == 'P') && (header[14] == '8') && (header[15] == 'X'))
                    {
                        Width = (header[24] | (header[25] << 8) | (header[26] << 16)) + 1;
                        Height = (header[27] | (header[28] << 8) | (header[29] << 16)) + 1;
                    }
                }

                // JPEG: the first start-of-frame marker's height and width
                else if ((header[0] == 0xFF) && (header[1] == 0xD8))
                {
                    Stream.Position = 2;
                    while (Stream.Position < Stream.Length)
                    {
                        if (Stream.ReadByte() != 0xFF)
                            return false;
                        int marker = Stream.ReadByte();
                        while (marker == 0xFF)
                            marker = Stream.ReadByte();
                        if ((marker == 0xD8) || ((marker >= 0xD0) && (marker <= 0xD7)) || (marker == 0x01))
                            continue;

                        int length = (Stream.ReadByte() << 8) | Stream.ReadByte();
                        bool startOfFrame = (marker >= 0xC0) && (marker <= 0xCF) && (marker != 0xC4) && (marker != 0xC8) && (marker != 0xCC);
                        if (startOfFrame)
                        {
                            Stream.ReadByte();  // precision
                            Height = (Stream.ReadByte() << 8) | Stream.ReadByte();
                            Width = (Stream.ReadByte() << 8) | Stream.ReadByte();
                            break;
                        }
                        if (length < 2)
                            return false;
                        Stream.Position += length - 2;
                    }
                }
            }
            catch
            {
                Width = Height = 0;
            }

            if ((Width <= 0) || (Height <= 0))
            {
                Width = Height = 0;
                return false;
            }
            return true;
        }

        private static int read_fully(Stream Stream, byte[] Buffer)
        {
            int total = 0;
            while (total < Buffer.Length)
            {
                int read = Stream.Read(Buffer, total, Buffer.Length - total);
                if (read <= 0)
                    break;
                total += read;
            }
            return total;
        }

        private static int big_endian_32(byte[] Bytes, int Offset)
        {
            return (Bytes[Offset] << 24) | (Bytes[Offset + 1] << 16) | (Bytes[Offset + 2] << 8) | Bytes[Offset + 3];
        }

        private static int little_endian_32(byte[] Bytes, int Offset)
        {
            return Bytes[Offset] | (Bytes[Offset + 1] << 8) | (Bytes[Offset + 2] << 16) | (Bytes[Offset + 3] << 24);
        }
    }
}
