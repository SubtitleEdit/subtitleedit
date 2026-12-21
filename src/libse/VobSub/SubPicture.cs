using Nikse.SubtitleEdit.Core.Common;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Nikse.SubtitleEdit.Core.VobSub
{
    /// <summary>
    /// Subtitle Picture - see http://www.mpucoder.com/DVD/spu.html for more info
    /// </summary>
    public class SubPicture
    {
        private enum DisplayControlCommand
        {
            ForcedStartDisplay = 0,
            StartDisplay = 1,
            StopDisplay = 2,
            SetColor = 3,
            SetContrast = 4,
            SetDisplayArea = 5,
            SetPixelDataAddress = 6,
            ChangeColorAndContrast = 7,
            End = 0xFF,
        }

        public readonly int SubPictureDateSize;
        public TimeSpan Delay;
        private readonly byte[] _data;
        public SKRectI ImageDisplayArea;

        /// <summary>
        /// How far the ink starts in from the top-left of <see cref="ImageDisplayArea"/>, as
        /// found by the last <see cref="GetBitmap"/> call - the offset the cropped bitmap was
        /// cut at. Many discs declare a display area far larger than the text (some the whole
        /// frame), so pairing the cropped bitmap with the display area's origin puts it in the
        /// wrong place; use <see cref="ImagePosition"/> for where the cropped bitmap sits.
        /// </summary>
        public SKPointI ImageCropOffset { get; private set; }

        /// <summary>
        /// Screen position of the bitmap <see cref="GetBitmap"/> returns with cropping on
        /// (the default): the display area's origin plus <see cref="ImageCropOffset"/>.
        /// Only meaningful after <see cref="GetBitmap"/> has run, which fills in both.
        /// </summary>
        public SKPointI ImagePosition => new SKPointI(ImageDisplayArea.Left + ImageCropOffset.X, ImageDisplayArea.Top + ImageCropOffset.Y);

        public bool Forced { get; private set; }
        private readonly int _pixelDataAddressOffset;
        private readonly int _startDisplayControlSequenceTableAddress;

        public SubPicture(byte[] data)
        {
            _data = data;
            SubPictureDateSize = Helper.GetEndianWord(_data, 0);
            _startDisplayControlSequenceTableAddress = Helper.GetEndianWord(_data, 2);
            ParseDisplayControlCommands(false, null, null, false, false);
        }

        /// <summary>
        /// For SP packet with DVD sub pictures
        /// </summary>
        /// <param name="data">Byte data buffer</param>
        /// <param name="startDisplayControlSequenceTableAddress">Address of first control sequence in data</param>
        /// <param name="pixelDataAddressOffset">Bitmap pixel data address offset</param>
        public SubPicture(byte[] data, int startDisplayControlSequenceTableAddress, int pixelDataAddressOffset)
        {
            _data = data;
            SubPictureDateSize = _data.Length;
            _startDisplayControlSequenceTableAddress = startDisplayControlSequenceTableAddress;
            _pixelDataAddressOffset = pixelDataAddressOffset;
            ParseDisplayControlCommands(false, null, null, false, false);
        }

        /// <summary>
        /// Generates the current subtitle image
        /// </summary>
        /// <param name="colorLookupTable">The Color LookUp Table (CLUT), if null then only the four colors are used (should contain 16 elements if not null)</param>
        /// <param name="background">Background color</param>
        /// <param name="pattern">Color</param>
        /// <param name="emphasis1">Color</param>
        /// <param name="emphasis2">Color</param>
        /// <param name="useCustomColors">Use custom colors instead of lookup table</param>
        /// <param name="crop">Crop result image</param>
        /// <returns>Subtitle image</returns>
        public SKBitmap GetBitmap(List<SKColor> colorLookupTable, SKColor background, SKColor pattern, SKColor emphasis1, SKColor emphasis2, bool useCustomColors, bool crop = true)
        {
            var fourColors = new List<SKColor> { background, pattern, emphasis1, emphasis2 };
            return ParseDisplayControlCommands(true, colorLookupTable, fourColors, useCustomColors, crop);
        }

        /// <summary>
        /// Standalone DVD SUP has no IFO color table. Identify the outline by its
        /// contact with the transparent background, retaining the inner antialiasing.
        /// </summary>
        public SKBitmap GetDvdSupBitmap()
        {
            // Keep the three opaque indices distinguishable until the outline is known.
            var bitmap = GetBitmap(null, SKColors.Transparent, SKColors.Red, SKColors.Green, SKColors.Blue, false);
            var pixels = bitmap.Pixels;
            var width = bitmap.Width;
            var counts = new int[4];
            var edges = new int[4];
            static int Index(SKColor c) => c.Alpha == 0 ? 0 : c.Red != 0 ? 1 : c.Green != 0 ? 2 : 3;

            bool TouchesBackground(int i) =>
                i < width || i >= pixels.Length - width || i % width == 0 || i % width == width - 1 ||
                pixels[i - width].Alpha == 0 || pixels[i + width].Alpha == 0 ||
                pixels[i - 1].Alpha == 0 || pixels[i + 1].Alpha == 0;

            for (var i = 0; i < pixels.Length; i++)
            {
                var index = Index(pixels[i]);
                if (index != 0)
                {
                    counts[index]++;
                    if (TouchesBackground(i))
                    {
                        edges[index]++;
                    }
                }
            }

            // Look for fill between two stretches of the outline on the same
            // scanline. A separate solid mark can have interior pixels of its own.
            bool EnclosesFill(int candidate)
            {
                for (var row = 0; row < pixels.Length; row += width)
                {
                    var seenOutline = false;
                    var seenFill = false;
                    for (var x = row; x < row + width; x++)
                    {
                        var color = Index(pixels[x]);
                        if (color == 0)
                        {
                            seenOutline = seenFill = false;
                        }
                        else if (color == candidate)
                        {
                            if (seenFill)
                            {
                                return true;
                            }

                            seenOutline = true;
                        }
                        else if (seenOutline && !TouchesBackground(x))
                        {
                            seenFill = true;
                        }
                    }
                }

                return false;
            }

            // Require one color to account for over 75% of the exposed
            // pixels, with a second color inside it. Otherwise prefer pattern.
            var outline = 0;
            var totalEdges = edges[1] + edges[2] + edges[3];
            var total = counts[1] + counts[2] + counts[3];
            for (var i = 1; i <= 3; i++)
            {
                // The fill must survive removal of exposed pixels. A detached
                // mark alone is insufficient evidence for inverting the pattern.
                var otherEdges = totalEdges - edges[i];
                var otherPixels = total - counts[i];
                if (edges[i] > 3 * otherEdges && otherPixels > otherEdges && EnclosesFill(i))
                {
                    outline = i;
                    break;
                }
            }

            var pattern = counts[1] > 0 ? 1 : counts[2] > 0 ? 2 : 3;
            for (var i = 0; i < pixels.Length; i++)
            {
                var index = Index(pixels[i]);
                if (index != 0)
                {
                    // Some encoders repeat the stroke color outside as a shadow.
                    var ink = outline == 0 ? index == pattern : index != outline && !TouchesBackground(i);
                    pixels[i] = ink ? SKColors.White : SKColors.Black;
                }
            }

            bitmap.Pixels = pixels;
            return bitmap;
        }

        private SKBitmap ParseDisplayControlCommands(bool createBitmap, List<SKColor> colorLookUpTable, List<SKColor> fourColors, bool useCustomColors, bool crop)
        {
            ImageDisplayArea = new SKRectI();
            ImageCropOffset = new SKPointI();
            SKBitmap bmp = null;
            var displayControlSequenceTableAddresses = new List<int>();
            var imageTopFieldDataAddress = 0;
            var imageBottomFieldDataAddress = 0;
            var bitmapGenerated = false;
            double largestDelay = -999999;
            var displayControlSequenceTableAddress = _startDisplayControlSequenceTableAddress - _pixelDataAddressOffset;
            var lastDisplayControlSequenceTableAddress = 0;
            displayControlSequenceTableAddresses.Add(displayControlSequenceTableAddress);
            var commandIndex = 0;
            while (displayControlSequenceTableAddress > lastDisplayControlSequenceTableAddress && displayControlSequenceTableAddress + 1 < _data.Length && commandIndex < _data.Length)
            {
                int delayBeforeExecute = Helper.GetEndianWord(_data, displayControlSequenceTableAddress + _pixelDataAddressOffset);
                commandIndex = displayControlSequenceTableAddress + 4 + _pixelDataAddressOffset;
                if (commandIndex >= _data.Length)
                {
                    break; // invalid index
                }

                int command = _data[commandIndex];
                int numberOfCommands = 0;
                while (command != (int)DisplayControlCommand.End && numberOfCommands < 1000 && commandIndex < _data.Length)
                {
                    numberOfCommands++;
                    switch (command)
                    {
                        case (int)DisplayControlCommand.ForcedStartDisplay: // 0
                            Forced = true;
                            commandIndex++;
                            break;
                        case (int)DisplayControlCommand.StartDisplay: // 1
                            commandIndex++;
                            break;
                        case (int)DisplayControlCommand.StopDisplay: // 2
                            Delay = TimeSpan.FromMilliseconds((delayBeforeExecute << 10) / 90.0);
                            if (createBitmap && Delay.TotalMilliseconds > largestDelay) // in case of more than one images, just use the one with the largest display time
                            {
                                largestDelay = Delay.TotalMilliseconds;
                                bmp?.Dispose();
                                bmp = GenerateBitmap(ImageDisplayArea, imageTopFieldDataAddress, imageBottomFieldDataAddress, fourColors, crop);
                                bitmapGenerated = true;
                            }
                            commandIndex++;
                            break;
                        case (int)DisplayControlCommand.SetColor: // 3
                            if (colorLookUpTable != null && fourColors.Count == 4 && _data.Length > commandIndex + 2)
                            {
                                byte[] imageColor = { _data[commandIndex + 1], _data[commandIndex + 2] };
                                if (!useCustomColors)
                                {
                                    SetColor(fourColors, 3, imageColor[0] >> 4, colorLookUpTable);
                                    SetColor(fourColors, 2, imageColor[0] & 0b00001111, colorLookUpTable);
                                    SetColor(fourColors, 1, imageColor[1] >> 4, colorLookUpTable);
                                    SetColor(fourColors, 0, imageColor[1] & 0b00001111, colorLookUpTable);
                                }
                            }
                            commandIndex += 3;
                            break;
                        case (int)DisplayControlCommand.SetContrast: // 4
                            if (colorLookUpTable != null && fourColors.Count == 4 && _data.Length > commandIndex + 2)
                            {
                                var imageContrast = new[] { _data[commandIndex + 1], _data[commandIndex + 2] };
                                if (imageContrast[0] + imageContrast[1] > 0)
                                {
                                    SetTransparency(fourColors, 3, (imageContrast[0] & 0xF0) >> 4);
                                    SetTransparency(fourColors, 2, imageContrast[0] & 0b00001111);
                                    SetTransparency(fourColors, 1, (imageContrast[1] & 0xF0) >> 4);
                                    SetTransparency(fourColors, 0, imageContrast[1] & 0b00001111);
                                }
                            }
                            commandIndex += 3;
                            break;
                        case (int)DisplayControlCommand.SetDisplayArea: // 5
                            if (_data.Length > commandIndex + 6 && ImageDisplayArea.Width == 0 && ImageDisplayArea.Height == 0)
                            {
                                var startingX = (_data[commandIndex + 1] << 8 | _data[commandIndex + 2]) >> 4;
                                var endingX = (_data[commandIndex + 2] & 0b00001111) << 8 | _data[commandIndex + 3];
                                var startingY = (_data[commandIndex + 4] << 8 | _data[commandIndex + 5]) >> 4;
                                var endingY = (_data[commandIndex + 5] & 0b00001111) << 8 | _data[commandIndex + 6];
                                ImageDisplayArea = new SKRectI(startingX, startingY, endingX, endingY);
                            }
                            commandIndex += 7;
                            break;
                        case (int)DisplayControlCommand.SetPixelDataAddress: // 6
                            imageTopFieldDataAddress = Helper.GetEndianWord(_data, commandIndex + 1) + _pixelDataAddressOffset;
                            imageBottomFieldDataAddress = Helper.GetEndianWord(_data, commandIndex + 3) + _pixelDataAddressOffset;
                            commandIndex += 5;
                            break;
                        case (int)DisplayControlCommand.ChangeColorAndContrast: // 7
                            commandIndex++;
                            //int parameterAreaSize = (int)Helper.GetEndian(_data, commandIndex, 2);
                            if (commandIndex + 1 < _data.Length)
                            {
                                int parameterAreaSize = _data[commandIndex + 1]; // this should be enough??? (no larger than 255 bytes)
                                if (colorLookUpTable != null)
                                {
                                    // TODO: Set fourColors
                                }
                                commandIndex += parameterAreaSize;
                            }
                            else
                            {
                                commandIndex++;
                            }
                            break;
                        default:
                            commandIndex++;
                            break;
                    }
                    if (commandIndex >= _data.Length) // in case of bad files...
                    {
                        break;
                    }

                    command = _data[commandIndex];
                }

                lastDisplayControlSequenceTableAddress = displayControlSequenceTableAddress;
                if (_pixelDataAddressOffset == -4)
                {
                    displayControlSequenceTableAddress = Helper.GetEndianWord(_data, commandIndex + 3);
                }
                else
                {
                    displayControlSequenceTableAddress = Helper.GetEndianWord(_data, displayControlSequenceTableAddress + 2);
                }
            }
            if (createBitmap && !bitmapGenerated) // StopDisplay not needed (delay will be zero - should be just before start of next subtitle)
            {
                bmp = GenerateBitmap(ImageDisplayArea, imageTopFieldDataAddress, imageBottomFieldDataAddress, fourColors, crop);
            }

            return bmp;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void SetColor(List<SKColor> fourColors, int fourColorIndex, int clutIndex, List<SKColor> colorLookUpTable)
        {
            if (clutIndex >= 0 && clutIndex < colorLookUpTable.Count && fourColorIndex >= 0)
            {
                fourColors[fourColorIndex] = colorLookUpTable[clutIndex];
            }
        }

        private static void SetTransparency(List<SKColor> fourColors, int fourColorIndex, int alpha)
        {
            // alpha: 0x0 = transparent, 0xF = opaque (in C# 0 is fully transparent, and 255 is fully opaque so we have to multiply by 17)

            if (fourColorIndex >= 0)
            {
                fourColors[fourColorIndex] = ColorUtils.FromArgb(alpha * 17, fourColors[fourColorIndex].Red, fourColors[fourColorIndex].Green, fourColors[fourColorIndex].Blue);
            }
        }

        private SKBitmap GenerateBitmap(SKRectI imageDisplayArea, int imageTopFieldDataAddress, int imageBottomFieldDataAddress, List<SKColor> fourColors, bool crop)
        {
            if (imageDisplayArea.Width <= 0 || imageDisplayArea.Height <= 0)
            {
                return new SKBitmap(1, 1);
            }

            // Bgra8888 explicitly: FastBitmap writes raw B,G,R,A bytes, and the platform
            // default color type is Rgba8888 on macOS/Linux, which would swap red/blue.
            var bmp = new SKBitmap(imageDisplayArea.Width + 1, imageDisplayArea.Height + 1, SKColorType.Bgra8888, SKAlphaType.Premul);
            if (fourColors[0] != SKColors.Transparent)
            {
                using (var canvas = new SKCanvas(bmp))
                {
                    using (var paint = new SKPaint { Color = fourColors[0] })
                    {
                        canvas.DrawRect(new SKRect(0, 0, bmp.Width, bmp.Height), paint);
                    }
                }
            }

            var fastBmp = new FastBitmap(bmp);
            fastBmp.LockImage();
            GenerateBitmap(_data, fastBmp, 0, imageTopFieldDataAddress, fourColors, 2);
            GenerateBitmap(_data, fastBmp, 1, imageBottomFieldDataAddress, fourColors, 2);
            var cropped = CropBitmapAndUnlock(fastBmp, fourColors[0], crop, out var cropOffset);
            ImageCropOffset = cropOffset;
            bmp.Dispose();
            return cropped;
        }

        // cropOffset: where the returned bitmap's top-left sits inside bmp (zero when nothing was cropped).
        private static SKBitmap CropBitmapAndUnlock(FastBitmap bmp, SKColor backgroundColor, bool crop, out SKPointI cropOffset)
        {
            cropOffset = new SKPointI();
            var y = 0;
            var c = backgroundColor;
            var minX = 0;
            var maxX = 0;
            var minY = 0;
            var maxY = 0;

            if (crop)
            {
                // Each scan below only ran while the palette's background color itself
                // looked like background (the loops seeded their pixel variable with it);
                // an opaque background color meant no cropping. The scans themselves only
                // ever tested pixel alpha, so read just the alpha bytes instead of building
                // an SKColor per pixel. IsBackgroundColor is alpha < 2.
                const byte alphaLimit = 2;
                var backgroundIsTransparent = IsBackgroundColor(backgroundColor);

                // Crop top
                if (backgroundIsTransparent)
                {
                    while (y < bmp.Height && bmp.IsRowTransparent(y, alphaLimit))
                    {
                        y++;
                    }
                }
                minY = y > 3 ? y - 3 : 0;

                // Crop left
                var x = 0;
                if (backgroundIsTransparent)
                {
                    while (x < bmp.Width && bmp.IsColumnTransparent(x, minY, alphaLimit))
                    {
                        x++;
                    }
                }
                minX = x > 3 ? x - 3 : 0;

                // Crop bottom
                y = bmp.Height - 1;
                if (backgroundIsTransparent)
                {
                    while (y > minY && bmp.IsRowTransparent(y, alphaLimit))
                    {
                        y--;
                    }
                }
                maxY = Math.Min(y + 7, bmp.Height - 1);

                // Crop right
                x = bmp.Width - 1;
                if (backgroundIsTransparent)
                {
                    while (x > minX && bmp.IsColumnTransparent(x, minY, alphaLimit))
                    {
                        x--;
                    }
                }
                maxX = Math.Min(x + 7, bmp.Width - 1);
            }

            bmp.UnlockImage();
            var bmpImage = bmp.GetBitmap();

            if (bmpImage.Width > 1 && bmpImage.Height > 1 && maxX - minX > 0 && maxY - minY > 0)
            {
                cropOffset = new SKPointI(minX, minY);
                return Crop(bmpImage, minX, minY, maxX - minX, maxY - minY);
            }

            // In SkiaSharp, we need to create a new bitmap and copy the pixels
            var clone = new SKBitmap(bmpImage.Width, bmpImage.Height);
            bmpImage.CopyTo(clone);
            
            return clone;
        }

        private static SKBitmap Crop(SKBitmap source, int x, int y, int width, int height)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            if (width <= 0 || height <= 0)
                return null;

            // Clamp to source bounds (avoid out-of-range)
            if (x < 0) x = 0;
            if (y < 0) y = 0;
            if (x + width > source.Width) width = source.Width - x;
            if (y + height > source.Height) height = source.Height - y;

            var rect = SKRectI.Create(x, y, width, height);

            var target = new SKBitmap(rect.Width, rect.Height, source.ColorType, source.AlphaType);
            using (var canvas = new SKCanvas(target))
            {
                canvas.DrawBitmap(source, rect, new SKRect(0, 0, rect.Width, rect.Height));
            }

            return target;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsBackgroundColor(SKColor c)
        {
            return c.Alpha < 2;
        }

        public static void GenerateBitmap(byte[] data, FastBitmap bmp, int startY, int dataAddress, List<SKColor> fourColors, int addY)
        {
            var index = 0;
            var onlyHalf = false;
            var y = startY;
            var x = 0;
            var colorZeroValue = fourColors[0].ToArgb();
            while (y < bmp.Height && dataAddress + index + 2 < data.Length)
            {
                index += DecodeRle(dataAddress + index, data, out var color, out var runLength, ref onlyHalf, out var restOfLine);
                if (restOfLine)
                {
                    runLength = bmp.Width - x;
                }

                var c = fourColors[color]; // set color via the four colors
                if (runLength > 0)
                {
                    // The old per-pixel loop drew columns x..Width-2 normally and, when the
                    // run reached the last column, drew that pixel too, then wrapped to the
                    // next line and discarded the rest of the run. Fill the run in one go.
                    var end = x + runLength; // exclusive
                    if (end <= bmp.Width - 1)
                    {
                        if (y < bmp.Height && c.ToArgb() != colorZeroValue)
                        {
                            bmp.SetPixel(x, y, c, runLength);
                        }

                        x = end;
                    }
                    else
                    {
                        if (y < bmp.Height && c.ToArgb() != colorZeroValue)
                        {
                            bmp.SetPixel(x, y, c, bmp.Width - x);
                        }

                        if (onlyHalf)
                        {
                            onlyHalf = false;
                            index++;
                        }

                        x = 0;
                        y += addY;
                    }
                }
            }
        }

        private static int DecodeRle(int index, byte[] data, out int color, out int runLength, ref bool onlyHalf, out bool restOfLine)
        {
            //Value      Bits   n=length, c=color
            //1-3        4      nncc               (half a byte)
            //4-15       8      00nnnncc           (one byte)
            //16-63     12      0000nnnnnncc       (one and a half byte)
            //64-255    16      000000nnnnnnnncc   (two bytes)
            // When reaching EndOfLine, index is byte aligned (skip 4 bits if necessary)
            restOfLine = false;
            byte b1 = data[index];
            byte b2 = data[index + 1];

            if (onlyHalf)
            {
                byte b3 = data[index + 2];
                b1 = (byte)(((b1 & 0b00001111) << 4) | ((b2 & 0b11110000) >> 4));
                b2 = (byte)(((b2 & 0b00001111) << 4) | ((b3 & 0b11110000) >> 4));
            }

            if (b1 >> 2 == 0)
            {
                runLength = (b1 << 6) | (b2 >> 2);
                color = b2 & 0b00000011;
                if (runLength == 0)
                {
                    // rest of line + skip 4 bits if Only half
                    restOfLine = true;
                    if (onlyHalf)
                    {
                        onlyHalf = false;
                        return 3;
                    }
                }
                return 2;
            }

            if (b1 >> 4 == 0)
            {
                runLength = (b1 << 2) | (b2 >> 6);
                color = (b2 & 0b00110000) >> 4;
                if (onlyHalf)
                {
                    onlyHalf = false;
                    return 2;
                }
                onlyHalf = true;
                return 1;
            }

            if (b1 >> 6 == 0)
            {
                runLength = b1 >> 2;
                color = b1 & 0b00000011;
                return 1;
            }

            runLength = b1 >> 6;
            color = (b1 & 0b00110000) >> 4;

            if (onlyHalf)
            {
                onlyHalf = false;
                return 1;
            }
            onlyHalf = true;

            return 0;
        }
    }
}
