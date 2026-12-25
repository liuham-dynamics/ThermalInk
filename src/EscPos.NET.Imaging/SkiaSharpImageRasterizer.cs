using System;
using System.IO;
using SkiaSharp;

namespace EscPos.NET.Imaging
{
    /// <summary>
    /// Broad-format rasterizer powered by SkiaSharp. Used automatically when this
    /// EscPos.NET.Imaging assembly is present; supports WebP in addition to the
    /// formats handled by the core StbImageSharp rasterizer.
    /// </summary>
    public sealed class SkiaSharpImageRasterizer : IPrinterImageRasterizer
    {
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

            RasterPipeline.ValidateOptions(options);

            try
            {
                using var stream = new SKMemoryStream(encodedImage);
                using var codec = SKCodec.Create(stream);
                if (codec == null)
                {
                    throw new InvalidDataException(
                        "The image could not be decoded by SkiaSharp. The data may be corrupt or in an unsupported format.");
                }

                var sourceInfo = codec.Info;
                RasterPipeline.ValidateDimensions(sourceInfo.Width, sourceInfo.Height, options, "Input image");

                var info = new SKImageInfo(sourceInfo.Width, sourceInfo.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
                var pixels = new byte[info.BytesSize];
                var result = codec.GetPixels(info, pixels);
                if (result != SKCodecResult.Success)
                {
                    throw new InvalidDataException($"SkiaSharp failed to decode the image ({result}).");
                }

                return RasterPipeline.Process(pixels, info.Width, info.Height, options);
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidDataException && ex is not OutOfMemoryException)
            {
                throw new InvalidDataException(
                    "The image could not be decoded by SkiaSharp. The data may be corrupt or in an unsupported format.", ex);
            }
        }
    }
}
