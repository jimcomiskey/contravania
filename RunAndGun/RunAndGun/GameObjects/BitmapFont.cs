using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace RunAndGun
{
    /// <summary>
    /// Draws text with the font from the player's own Contra ROM (see RomExtractor.Core.FontSheet).
    /// The ROM only has digits, a period and capital letters: lowercase letters are drawn as capitals,
    /// and spaces and any other character are drawn as blanks.
    /// </summary>
    class BitmapFont
    {
        public const int GlyphSize = RomExtractor.Core.FontSheet.GlyphSize;

        private readonly Texture2D _glyphs;

        private BitmapFont(Texture2D glyphs)
        {
            _glyphs = glyphs;
        }

        public static BitmapFont Load(ContentManager content)
        {
            if (!RomData.TryLoadSprite(content, RomExtractor.Core.FontSheet.FileName, out Texture2D glyphs))
                throw new InvalidOperationException("The game's text needs the font generated from your Contra (USA) ROM (" + RomExtractor.Core.FontSheet.FileName + "). Restart the game and select the ROM when asked.");
            return new BitmapFont(glyphs);
        }

        public void DrawString(SpriteBatch spriteBatch, string text, Vector2 position, Color color)
        {
            int left = (int)Math.Round(position.X), top = (int)Math.Round(position.Y);
            for (int i = 0; i < text.Length; i++)
            {
                int glyph = RomExtractor.Core.FontSheet.Characters.IndexOf(char.ToUpperInvariant(text[i]));
                if (glyph < 0)
                    continue;

                Rectangle source = new Rectangle(
                    (glyph % RomExtractor.Core.FontSheet.Columns) * GlyphSize,
                    (glyph / RomExtractor.Core.FontSheet.Columns) * GlyphSize,
                    GlyphSize,
                    GlyphSize);
                spriteBatch.Draw(_glyphs, new Vector2(left + i * GlyphSize, top), source, color);
            }
        }
    }
}
