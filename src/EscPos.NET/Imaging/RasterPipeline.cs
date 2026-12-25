using System;
using System.IO;

namespace EscPos.NET.Imaging
{
    internal static class RasterPipeline
    {
        // Stucki error diffusion kernel (divisor 42).
        private static readonly int[] OffsetX = { 1, 2, -2, -1, 0, 1, 2, -2, -1, 0, 1, 2 };
        private static readonly int[] OffsetY = { 0, 0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2 };
        private static readonly float[] Weight = { 8, 4, 2, 4, 8, 4, 2, 1, 2, 4, 2, 1 };
        private const float StuckiDivisor = 42f;

        public static PrinterBitmap Process(byte[] rgba, int width, int height, ImageRasterOptions options)
        {
            if (rgba == null)
            {
                throw new ArgumentNullException(nameof(rgba));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            ValidateOptions(options);
            ValidateDimensions(width, height, options, "Input image");

            var targetWidth = width;
            var targetHeight = height;
            if (options.MaxWidth.HasValue || options.MaxHeight.HasValue)
            {
                FitDimensions(width, height, options, out targetWidth, out targetHeight);
                ValidateDimensions(targetWidth, targetHeight, options, "Resized image");
            }

            var composited = CompositeOnWhite(rgba, width, height);
            var sized = targetWidth == width && targetHeight == height
                ? composited
                : Resize(composited, width, height, targetWidth, targetHeight);

            return new PrinterBitmap(targetWidth, targetHeight, DitherAndPack(sized, targetWidth, targetHeight, options.Threshold, options.Dither));
        }

        internal static void ValidateOptions(ImageRasterOptions options)
        {
            if (double.IsNaN(options.Threshold) || options.Threshold < 0d || options.Threshold > 1d)
            {
                throw new ArgumentOutOfRangeException(nameof(options.Threshold), "Threshold must be between 0 and 1.");
            }

            if (options.MaxPixels <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options.MaxPixels), "MaxPixels must be positive.");
            }

            if (options.MaxDimension <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options.MaxDimension), "MaxDimension must be positive.");
            }

            if (options.MaxWidth.HasValue && options.MaxWidth.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options.MaxWidth), "MaxWidth must be positive when specified.");
            }

            if (options.MaxHeight.HasValue && options.MaxHeight.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options.MaxHeight), "MaxHeight must be positive when specified.");
            }
        }

        internal static void ValidateDimensions(int width, int height, ImageRasterOptions options, string label)
        {
            if (width <= 0 || height <= 0)
            {
                throw new InvalidDataException($"{label} has invalid dimensions {width}x{height}.");
            }

            if (width > options.MaxDimension || height > options.MaxDimension || (long)width * height > options.MaxPixels)
            {
                throw new InvalidDataException(
                    $"{label} dimensions {width}x{height} exceed configured limits (max side {options.MaxDimension}, max pixels {options.MaxPixels}).");
            }
        }

        private static void FitDimensions(int width, int height, ImageRasterOptions options, out int targetWidth, out int targetHeight)
        {
            var maxWidth = options.MaxWidth ?? int.MaxValue;
            var maxHeight = options.MaxHeight ?? int.MaxValue;

            var scale = Math.Min((double)maxWidth / width, (double)maxHeight / height);
            targetWidth = Math.Max(1, (int)Math.Round(width * scale, MidpointRounding.ToEven));
            targetHeight = Math.Max(1, (int)Math.Round(height * scale, MidpointRounding.ToEven));

            if (targetWidth > maxWidth)
            {
                targetWidth = maxWidth;
            }

            if (targetHeight > maxHeight)
            {
                targetHeight = maxHeight;
            }
        }

        private static byte[] CompositeOnWhite(byte[] rgba, int width, int height)
        {
            var pixels = checked(width * height);
            var result = new byte[checked(pixels * 4)];

            for (var i = 0; i < pixels; i++)
            {
                var offset = i * 4;
                var alpha = rgba[offset + 3];
                if (alpha == 255)
                {
                    result[offset] = rgba[offset];
                    result[offset + 1] = rgba[offset + 1];
                    result[offset + 2] = rgba[offset + 2];
                }
                else
                {
                    var inv = 255 - alpha;
                    result[offset] = (byte)((rgba[offset] * alpha + 255 * inv + 127) / 255);
                    result[offset + 1] = (byte)((rgba[offset + 1] * alpha + 255 * inv + 127) / 255);
                    result[offset + 2] = (byte)((rgba[offset + 2] * alpha + 255 * inv + 127) / 255);
                }

                result[offset + 3] = 255;
            }

            return result;
        }

        private static byte[] Resize(byte[] source, int sourceWidth, int sourceHeight, int width, int height)
        {
            if (width == sourceWidth && height == sourceHeight)
            {
                return source;
            }

            return width <= sourceWidth && height <= sourceHeight
                ? DownscaleAreaAverage(source, sourceWidth, sourceHeight, width, height)
                : UpscaleBilinear(source, sourceWidth, sourceHeight, width, height);
        }

        private static byte[] DownscaleAreaAverage(byte[] source, int sourceWidth, int sourceHeight, int width, int height)
        {
            var result = new byte[checked(width * height * 4)];
            var xRatio = (double)sourceWidth / width;
            var yRatio = (double)sourceHeight / height;

            for (var dy = 0; dy < height; dy++)
            {
                var sy0 = dy * yRatio;
                var sy1 = (dy + 1) * yRatio;
                var iy0 = (int)Math.Floor(sy0);
                var iy1 = Math.Min(sourceHeight, (int)Math.Ceiling(sy1));

                for (var dx = 0; dx < width; dx++)
                {
                    var sx0 = dx * xRatio;
                    var sx1 = (dx + 1) * xRatio;
                    var ix0 = (int)Math.Floor(sx0);
                    var ix1 = Math.Min(sourceWidth, (int)Math.Ceiling(sx1));

                    double r = 0, g = 0, b = 0, total = 0;
                    for (var sy = iy0; sy < iy1; sy++)
                    {
                        var wy = Math.Min(sy + 1, sy1) - Math.Max(sy, sy0);
                        if (wy <= 0)
                        {
                            continue;
                        }

                        for (var sx = ix0; sx < ix1; sx++)
                        {
                            var wx = Math.Min(sx + 1, sx1) - Math.Max(sx, sx0);
                            if (wx <= 0)
                            {
                                continue;
                            }

                            var weight = wx * wy;
                            var offset = (sy * sourceWidth + sx) * 4;
                            r += source[offset] * weight;
                            g += source[offset + 1] * weight;
                            b += source[offset + 2] * weight;
                            total += weight;
                        }
                    }

                    var dest = (dy * width + dx) * 4;
                    if (total > 0)
                    {
                        result[dest] = ClampToByte(r / total);
                        result[dest + 1] = ClampToByte(g / total);
                        result[dest + 2] = ClampToByte(b / total);
                    }

                    result[dest + 3] = 255;
                }
            }

            return result;
        }

        private static byte[] UpscaleBilinear(byte[] source, int sourceWidth, int sourceHeight, int width, int height)
        {
            var result = new byte[checked(width * height * 4)];
            var xRatio = (double)sourceWidth / width;
            var yRatio = (double)sourceHeight / height;

            for (var dy = 0; dy < height; dy++)
            {
                var sy = (dy + 0.5) * yRatio - 0.5;
                if (sy < 0) sy = 0;
                if (sy > sourceHeight - 1) sy = sourceHeight - 1;
                var y0 = (int)Math.Floor(sy);
                var y1 = Math.Min(y0 + 1, sourceHeight - 1);
                var fy = sy - y0;

                for (var dx = 0; dx < width; dx++)
                {
                    var sx = (dx + 0.5) * xRatio - 0.5;
                    if (sx < 0) sx = 0;
                    if (sx > sourceWidth - 1) sx = sourceWidth - 1;
                    var x0 = (int)Math.Floor(sx);
                    var x1 = Math.Min(x0 + 1, sourceWidth - 1);
                    var fx = sx - x0;

                    var i00 = (y0 * sourceWidth + x0) * 4;
                    var i10 = (y0 * sourceWidth + x1) * 4;
                    var i01 = (y1 * sourceWidth + x0) * 4;
                    var i11 = (y1 * sourceWidth + x1) * 4;

                    var dest = (dy * width + dx) * 4;
                    for (var c = 0; c < 3; c++)
                    {
                        var top = source[i00 + c] * (1 - fx) + source[i10 + c] * fx;
                        var bottom = source[i01 + c] * (1 - fx) + source[i11 + c] * fx;
                        result[dest + c] = ClampToByte(top * (1 - fy) + bottom * fy);
                    }

                    result[dest + 3] = 255;
                }
            }

            return result;
        }

        private static byte[] DitherAndPack(byte[] rgba, int width, int height, double threshold, bool dither)
        {
            var pixels = checked(width * height);
            var gray = new float[pixels];

            for (var i = 0; i < pixels; i++)
            {
                var offset = i * 4;
                gray[i] = (0.2126f * rgba[offset] + 0.7152f * rgba[offset + 1] + 0.0722f * rgba[offset + 2]) / 255f;
            }

            var bytesPerRow = ((width + 7) & ~7) / 8;
            var packed = new byte[checked(bytesPerRow * height)];
            var thresholdF = (float)threshold;

            for (var y = 0; y < height; y++)
            {
                var rowStart = y * bytesPerRow;
                for (var x = 0; x < width; x++)
                {
                    var index = y * width + x;
                    var value = gray[index];
                    var black = value < thresholdF;

                    if (black)
                    {
                        packed[rowStart + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                    }

                    if (!dither)
                    {
                        continue;
                    }

                    var error = value - (black ? 0f : 1f);
                    if (error == 0f)
                    {
                        continue;
                    }

                    for (var k = 0; k < Weight.Length; k++)
                    {
                        var nx = x + OffsetX[k];
                        var ny = y + OffsetY[k];
                        if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                        {
                            continue;
                        }

                        gray[ny * width + nx] += error * Weight[k] / StuckiDivisor;
                    }
                }
            }

            return packed;
        }

        private static byte ClampToByte(double value)
        {
            if (value <= 0) return 0;
            if (value >= 255) return 255;
            return (byte)Math.Round(value, MidpointRounding.AwayFromZero);
        }
    }
}
