using System.Collections.Generic;

namespace DuckGame
{
    /// <summary>
    /// Android has no GDI+ system font rasterizer. Duck Game's crisp bitmap
    /// fonts (smallFont etc.) are used instead; user-selected Windows fonts
    /// fall back to those bitmap fonts.
    /// </summary>
    internal static class FontGDIContext
    {
        public static Dictionary<string, RasterFont.Data> _fontDatas = new Dictionary<string, RasterFont.Data>();

        public static string GetName(string pFont) => null;

        public static unsafe RasterFont.Data CreateRasterFontData(string pFont, float pSize)
        {
            return new RasterFont.Data
            {
                name = pFont,
                fontSize = pSize,
                fontHeight = 0,
                characters = new List<BitmapFont_CharacterInfo>(),
                colors = null,
                colorsWidth = 0,
                colorsHeight = 0
            };
        }
    }
}
