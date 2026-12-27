/*
 * Greenshot - a free and open source screenshot tool
 * Copyright (C) 2007-2026 Thomas Braun, Jens Klingen, Robin Krom
 *
 * For more information see: https://getgreenshot.org/
 * The Greenshot project is hosted on GitHub https://github.com/greenshot/greenshot
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <https://www.gnu.org/licenses/>.
 */

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Dapplo.Windows.Common.Structs;
using Greenshot.Base.Core;
using SixLabors.ImageSharp.PixelFormats;

namespace Greenshot.Editor.Drawing
{
    /// <summary>
    /// Fills a shape by multiplying the color with what is under it, like a highlighter pen on paper: white takes the color, black stays
    /// black. GDI+ has no blend modes, so the pixels under the shape are read from the bitmap which is drawn on.
    /// </summary>
    internal static class MultiplyFill
    {
        /// <summary>
        /// Fill the path
        /// </summary>
        /// <param name="graphics">Graphics of the bitmap, without a transformation</param>
        /// <param name="bitmap">The bitmap which is drawn on</param>
        /// <param name="path">The shape, in pixels of the bitmap</param>
        /// <param name="color">The color, its alpha is the strength</param>
        public static void Fill(Graphics graphics, Bitmap bitmap, GraphicsPath path, Color color)
        {
            // One pixel more for the smoothed edges, and only the part which is repainted
            var area = Rectangle.Ceiling(path.GetBounds());
            area.Inflate(1, 1);
            area.Intersect(new Rectangle(0, 0, bitmap.Width, bitmap.Height));
            area.Intersect(Rectangle.Ceiling(graphics.ClipBounds));
            if (area.Width <= 0 || area.Height <= 0)
            {
                return;
            }

            // The alpha of the mask is how much of each pixel the shape covers
            using var mask = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
            using (var maskGraphics = Graphics.FromImage(mask))
            {
                maskGraphics.SmoothingMode = SmoothingMode.HighQuality;
                maskGraphics.TranslateTransform(-area.X, -area.Y);
                maskGraphics.FillPath(Brushes.White, path);
            }

            using Bitmap filled = ImageHelper.CloneArea(bitmap, new NativeRect(area.X, area.Y, area.Width, area.Height), PixelFormat.Format32bppArgb);
            BitmapPixels.ProcessPixelRows<Bgra32, Bgra32>(filled, ImageLockMode.ReadWrite, mask, ImageLockMode.ReadOnly, (pixels, coverage) =>
            {
                for (int y = 0; y < pixels.Height; y++)
                {
                    var row = pixels.GetRowSpan(y);
                    var coverageRow = coverage.GetRowSpan(y);
                    for (int x = 0; x < row.Length; x++)
                    {
                        if (coverageRow[x].A != 0)
                        {
                            Blend(ref row[x], color, color.A / 255f * (coverageRow[x].A / 255f));
                        }
                    }
                }
            });

            var state = graphics.Save();
            // The blended pixels replace the ones they were made from, exactly 1:1
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(filled, area, new Rectangle(0, 0, filled.Width, filled.Height), GraphicsUnit.Pixel);
            graphics.Restore(state);
        }

        /// <summary>
        /// Multiply with alpha: where nothing is under the shape (a transparent image) there is nothing to multiply with, the color itself shows
        /// </summary>
        private static void Blend(ref Bgra32 pixel, Color color, float strength)
        {
            float under = pixel.A / 255f;
            float alpha = strength + under - strength * under;
            if (alpha <= 0)
            {
                return;
            }

            byte Channel(byte backdrop, byte source)
            {
                float multiplied = source * (1 - under) + source * (backdrop / 255f) * under;
                return (byte)Math.Min(255, Math.Round((strength * multiplied + (1 - strength) * under * backdrop) / alpha));
            }

            pixel.R = Channel(pixel.R, color.R);
            pixel.G = Channel(pixel.G, color.G);
            pixel.B = Channel(pixel.B, color.B);
            pixel.A = (byte)Math.Round(alpha * 255);
        }
    }
}
