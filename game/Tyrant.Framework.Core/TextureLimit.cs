using System;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// Mod textures at the game's texture quality. The game's setting (Full, Half, Quarter: Unity's global mipmap limit 0, 1, 2)
    /// leaves the largest mips of its own textures out of memory; Unity does not apply it to a texture made by a script, so
    /// Tyrant builds a mod's texture from the smaller level itself.
    /// </summary>
    public static class TextureLimit
    {
        /// <summary>
        /// How many of the largest levels to leave out: <paramref name="limit"/>, or fewer when the texture has no more levels.
        /// With <paramref name="blocks"/> (a compressed texture) the largest level left must be whole 4×4 blocks.
        /// </summary>
        public static int Skip(int width, int height, int mipCount, int limit, bool blocks)
        {
            var skip = 0;
            while (skip < limit && skip + 1 < mipCount)
            {
                int w = Side(width, skip + 1), h = Side(height, skip + 1);
                if (blocks && (w % 4 != 0 || h % 4 != 0)) break;
                skip++;
            }
            return skip;
        }

        /// <summary>A side's length at a level (Unity halves and rounds down, never below 1).</summary>
        public static int Side(int side, int level) => Math.Max(1, side >> level);

        /// <summary>The pixels of the first <paramref name="levels"/> levels: where the next one starts in an uncompressed texture.</summary>
        public static long PixelsBefore(int width, int height, int levels)
        {
            long total = 0;
            for (var level = 0; level < levels; level++) total += (long)Side(width, level) * Side(height, level);
            return total;
        }
    }
}
