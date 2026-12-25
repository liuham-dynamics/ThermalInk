using System;

namespace ThermalInk.Imaging
{
    /// <summary>
    /// A packed 1-bit-per-pixel raster image, row-major, MSB-first (bit 7 of each byte is the leftmost pixel).
    /// </summary>
    public sealed class PrinterBitmap
    {
        public PrinterBitmap(int width, int height, byte[] data)
        {
            if (width <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Width must be positive.");
            }

            if (height <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(height), "Height must be positive.");
            }

            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var bytesPerRow = ((width + 7) & ~7) / 8;
            var required = (long)bytesPerRow * height;
            if (required > int.MaxValue || data.Length < required)
            {
                throw new ArgumentException($"Data must contain at least {required} bytes for a {width}x{height} bitmap.", nameof(data));
            }

            Width = width;
            Height = height;
            BytesPerRow = bytesPerRow;
            Data = data;
        }

        public int Width { get; }

        public int Height { get; }

        public int BytesPerRow { get; }

        /// <summary>Packed 1-bpp data. Consumers must treat this array as read-only.</summary>
        public byte[] Data { get; }
    }
}
