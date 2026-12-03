#region Using directives

using System;
using System.Globalization;
using System.Net;
using System.Text;

#endregion

namespace SobekCM.Library.UI
{
    /// <summary> Draws a Code 39 barcode ( no check character ) as inline SVG, for the printed tracking sheet </summary>
    /// <remarks> Replaced Zen.Barcode, which drew a GIF with System.Drawing ( Windows only ) into the library's temp folder,
    /// which isn't served ( 2026-11-30 ).  SVG prints sharply at any size and needs no file.  Each character is nine elements,
    /// bar and space in turn, three of them wide; characters are separated by a narrow space, and the text is framed by the
    /// start / stop character ( * ) and a quiet zone of ten narrow widths. </remarks>
    public static class Code39_Barcode
    {
        /// <summary> The characters Code 39 can encode, in the order of <see cref="PATTERNS"/> </summary>
        private const string CHARACTERS = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. *$/+%";

        /// <summary> Each character's nine elements ( bar, space, bar, ... ), 1 for wide and 0 for narrow </summary>
        private static readonly string[] PATTERNS =
        {
            "000110100", "100100001", "001100001", "101100000", "000110001", "100110000", "001110000", "000100101", "100100100", "001100100",   // 0-9
            "100001001", "001001001", "101001000", "000011001", "100011000", "001011000", "000001101", "100001100", "001001100", "000011100",   // A-J
            "100000011", "001000011", "101000010", "000010011", "100010010", "001010010", "000000111", "100000110", "001000110", "000010110",   // K-T
            "110000001", "011000001", "111000000", "010010001", "110010000", "011010000",                                                       // U-Z
            "010000101", "110000100", "011000100", "010010100",                                                                                 // - . space *
            "010101000", "010100010", "010001010", "000101010"                                                                                  // $ / + %
        };

        /// <summary> Quiet zone on each side, in narrow widths </summary>
        private const int QUIET_ZONE = 10;

        /// <summary> Whether Code 39 can encode this text ( upper-case letters, digits and - . space $ / + % ) </summary>
        public static bool Can_Encode(string Text)
        {
            if (String.IsNullOrEmpty(Text))
                return false;
            foreach (char c in Text)
            {
                if ((c == '*') || (CHARACTERS.IndexOf(c) < 0))
                    return false;
            }
            return true;
        }

        /// <summary> The barcode's elements from the start character to the stop character, as 'n' ( narrow ) and 'w' ( wide ),
        /// bars and spaces in turn, starting with a bar ( with the narrow space between characters ) </summary>
        /// <param name="Text"> Text to encode ( see <see cref="Can_Encode"/> ) </param>
        /// <returns> The elements, or NULL if the text can't be encoded </returns>
        public static string Elements(string Text)
        {
            if (!Can_Encode(Text))
                return null;

            var builder = new StringBuilder();
            string framed = "*" + Text + "*";
            for (int i = 0; i < framed.Length; i++)
            {
                if (i > 0)
                    builder.Append('n');
                foreach (char element in PATTERNS[CHARACTERS.IndexOf(framed[i])])
                    builder.Append(element == '1' ? 'w' : 'n');
            }
            return builder.ToString();
        }

        /// <summary> The barcode as an inline SVG element, black bars on white </summary>
        /// <param name="Text"> Text to encode ( see <see cref="Can_Encode"/> ) </param>
        /// <param name="Height"> Height of the bars, in pixels </param>
        /// <param name="Id"> HTML id of the SVG element, or NULL </param>
        /// <param name="Narrow"> Width of a narrow element, in pixels </param>
        /// <param name="Wide"> Width of a wide element, in pixels ( 2 to 3 times the narrow one ) </param>
        /// <returns> The SVG element, or an empty string if the text can't be encoded </returns>
        public static string Svg(string Text, int Height, string Id = null, int Narrow = 2, int Wide = 5)
        {
            string elements = Elements(Text);
            if (elements == null)
                return String.Empty;

            var bars = new StringBuilder();
            int x = QUIET_ZONE * Narrow;
            bool bar = true;
            foreach (char element in elements)
            {
                int width = (element == 'w') ? Wide : Narrow;
                if (bar)
                    bars.Append("M" + x.ToString(CultureInfo.InvariantCulture) + " 0h" + width.ToString(CultureInfo.InvariantCulture) + "v" + Height.ToString(CultureInfo.InvariantCulture) + "h-" + width.ToString(CultureInfo.InvariantCulture) + "z");
                x += width;
                bar = !bar;
            }
            int total = x + (QUIET_ZONE * Narrow);

            string w = total.ToString(CultureInfo.InvariantCulture);
            string h = Height.ToString(CultureInfo.InvariantCulture);
            string label = WebUtility.HtmlEncode("Barcode " + Text);
            string id = String.IsNullOrEmpty(Id) ? String.Empty : " id=\"" + WebUtility.HtmlEncode(Id) + "\"";
            return "<svg xmlns=\"http://www.w3.org/2000/svg\"" + id + " width=\"" + w + "\" height=\"" + h + "\" viewBox=\"0 0 " + w + " " + h + "\" shape-rendering=\"crispEdges\" role=\"img\" aria-label=\"" + label + "\">" +
                   "<rect width=\"" + w + "\" height=\"" + h + "\" fill=\"#ffffff\"/><path fill=\"#000000\" d=\"" + bars + "\"/></svg>";
        }
    }
}
