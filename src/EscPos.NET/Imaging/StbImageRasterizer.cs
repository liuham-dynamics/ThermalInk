using System;
using System.IO;
using System.Text;
using StbImageSharp;

namespace EscPos.NET.Imaging
{
    /// <summary>
    /// Built-in pure-managed rasterizer powered by StbImageSharp.
    /// Supports PNG, JPEG, BMP, GIF (first frame), TGA, PSD, HDR and PNM.
    /// WebP, TIFF and SVG require the optional EscPos.NET.Imaging package.
    /// </summary>
    public sealed class StbImageRasterizer : IPrinterImageRasterizer
    {
        public static StbImageRasterizer Shared { get; } = new StbImageRasterizer();

        public PrinterBitmap Rasterize(byte[] encodedImage, ImageRasterOptions options)
        {
            if (encodedImage == null || encodedImage.Length == 0)
            {
                throw new ArgumentException("Image data must not be null or empty.", nameof(encodedImage));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var unsupported = DetectKnownUnsupportedFormat(encodedImage);
            if (unsupported != null)
            {
                throw new NotSupportedException(
                    $"The {unsupported} image format is not supported by the built-in StbImageSharp rasterizer. " +
                    "Install and reference the EscPos.NET.Imaging package (SkiaSharp-based, WebP supported), " +
                    "or supply a pre-rasterized PrinterBitmap.");
            }

            ImageResult result;
            try
            {
                result = ImageResult.FromMemory(encodedImage, ColorComponents.RedGreenBlueAlpha);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                throw new InvalidDataException(
                    "The image could not be decoded by StbImageSharp. The data may be corrupt or in an unsupported format. " +
                    "For WebP/TIFF/SVG support use the EscPos.NET.Imaging package or supply a pre-rasterized PrinterBitmap.",
                    ex);
            }

            if (result == null || result.Data == null || result.Width <= 0 || result.Height <= 0)
            {
                throw new InvalidDataException("The image decoder returned no pixel data.");
            }

            var expectedLength = (long)result.Width * result.Height * 4;
            if (result.Data.Length < expectedLength)
            {
                throw new InvalidDataException("The image decoder returned truncated pixel data.");
            }

            return RasterPipeline.Process(result.Data, result.Width, result.Height, options);
        }

        private static string DetectKnownUnsupportedFormat(byte[] data)
        {
            if (data.Length >= 12 &&
                data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
                data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P')
            {
                return "WebP";
            }

            if (data.Length >= 4 &&
                ((data[0] == 'I' && data[1] == 'I' && data[2] == 42 && data[3] == 0) ||
                 (data[0] == 'M' && data[1] == 'M' && data[2] == 0 && data[3] == 42) ||
                 (data[0] == 'I' && data[1] == 'I' && data[2] == 43 && data[3] == 0) ||
                 (data[0] == 'M' && data[1] == 'M' && data[2] == 0 && data[3] == 43)))
            {
                return "TIFF";
            }

            var prefixLength = Math.Min(data.Length, 1024);
            var text = Encoding.UTF8.GetString(data, 0, prefixLength).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            if (text.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) ||
                (text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) && text.IndexOf("<svg", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return "SVG";
            }

            return null;
        }
    }
}
