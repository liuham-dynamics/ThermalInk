using System;
using ThermalInk.Emitters.BaseCommandValues;
using ThermalInk.Imaging;
using ThermalInk.Utilities;

namespace ThermalInk.Emitters
{
    public abstract partial class BaseCommandEmitter : ICommandEmitter
    {
        private IPrinterImageRasterizer _imageRasterizer;

        /// <summary>
        /// Rasterizer used by the byte[] PrintImage/BufferImage overloads.
        /// When not explicitly set, resolves <see cref="ImageRasterizerResolver.Default"/>
        /// (StbImageSharp by default; auto-selects the ThermalInk.Imaging adapter when referenced).
        /// </summary>
        public IPrinterImageRasterizer ImageRasterizer
        {
            get => _imageRasterizer ?? ImageRasterizerResolver.Default;
            set => _imageRasterizer = value;
        }

        /// <summary>Limits and threshold options applied to image rasterization.</summary>
        public ImageRasterOptions ImageRasterOptions { get; set; } = new ImageRasterOptions();

        private byte[] GetImageHeader(int commandLength)
        {
            byte[] lengths = new byte[4];
            int i = 0;
            while (commandLength > 0)
            {
                lengths[i] = (byte)(commandLength & 0xFF);
                commandLength >>= 8;
                i++;
            }

            if (i >= 3)
            {
                return new byte[] { Cmd.GS, Images.ImageCmd8, Images.ImageCmdL, lengths[0], lengths[1], lengths[2], lengths[3] };
            }
            else
            {
                return new byte[] { Cmd.GS, Images.ImageCmdParen, Images.ImageCmdL, lengths[0], lengths[1] };
            }
        }

        /* Image Commands */
        public virtual byte[] SetImageDensity(bool isHiDPI)
        {
            ByteArrayBuilder builder = new ByteArrayBuilder();
            byte dpiSetting = isHiDPI ? (byte)0x33 : (byte)0x32; // TODO: is this right??
            byte[] baseCommand = new byte[] { 0x30, 0x31, dpiSetting, dpiSetting };
            builder.Append(GetImageHeader(baseCommand.Length));
            builder.Append(baseCommand);
            return builder.ToArray();
        }

        /// <summary>Decodes and rasterizes <paramref name="image"/> using <see cref="ImageRasterizer"/>, then builds the ESC/POS image command.</summary>
        public virtual byte[] BufferImage(byte[] image, int maxWidth = -1, bool isLegacy = false, int color = 1)
        {
            if (image == null)
            {
                throw new ArgumentNullException(nameof(image));
            }

            var options = (ImageRasterOptions ?? new ImageRasterOptions()).Clone();
            if (maxWidth != -1)
            {
                options.MaxWidth = maxWidth;
            }

            var bitmap = ImageRasterizer.Rasterize(image, options);
            return BufferImage(bitmap, isLegacy, color);
        }

        /// <summary>Builds the ESC/POS image command from an already rasterized bitmap (no decoder required).</summary>
        public virtual byte[] BufferImage(PrinterBitmap image, bool isLegacy = false, int color = 1)
        {
            if (image == null)
            {
                throw new ArgumentNullException(nameof(image));
            }

            byte colorByte;
            switch (color)
            {
                case 2:
                    colorByte = 0x32;
                    break;
                case 3:
                    colorByte = 0x33;
                    break;
                default:
                    colorByte = 0x31;
                    break;
            }

            int width = image.Width;
            int height = image.Height;
            byte heightL = (byte)height;
            byte heightH = (byte)(height >> 8);

            ByteArrayBuilder imageCommand = new ByteArrayBuilder();
            if (isLegacy)
            {
                var byteWidth = (width + 7 & -8) / 8;
                byte widthL = (byte)byteWidth;
                byte widthH = (byte)(byteWidth >> 8);
                imageCommand.Append(new byte[] { Cmd.GS, Images.ImageCmdLegacy, 0x30, 0x00, widthL, widthH, heightL, heightH });
            }
            else
            {
                byte widthL = (byte)width;
                byte widthH = (byte)(width >> 8);
                imageCommand.Append(new byte[] { 0x30, 0x70, 0x30, 0x01, 0x01, colorByte, widthL, widthH, heightL, heightH });
            }

            imageCommand.Append(image.Data);

            // Load image to print buffer
            if (isLegacy)
            {
                return imageCommand.ToArray();
            }

            ByteArrayBuilder response = new ByteArrayBuilder();
            byte[] imageCommandBytes = imageCommand.ToArray();
            response.Append(GetImageHeader(imageCommandBytes.Length));
            response.Append(imageCommandBytes);
            return response.ToArray();
        }

        public virtual byte[] WriteImageFromBuffer()
        {
            // Print image that's already buffered.
            ByteArrayBuilder response = new ByteArrayBuilder();
            byte[] printCommandBytes = new byte[] { 0x30, 0x32 };
            response.Append(GetImageHeader(printCommandBytes.Length));
            response.Append(printCommandBytes);
            return response.ToArray();
        }

        public virtual byte[] PrintImage(byte[] image, bool isHiDPI, bool isLegacy = false, int maxWidth = -1, int color = 1)
        {
            if (isLegacy)
            {
                return ByteSplicer.Combine(BufferImage(image, maxWidth, isLegacy));
            }
            else
            {
                return ByteSplicer.Combine(SetImageDensity(isHiDPI), BufferImage(image, maxWidth, isLegacy, color), WriteImageFromBuffer());
            }
        }

        /// <summary>Prints an already rasterized bitmap (no decoder required).</summary>
        public virtual byte[] PrintImage(PrinterBitmap image, bool isHiDPI, bool isLegacy = false, int color = 1)
        {
            if (isLegacy)
            {
                return BufferImage(image, isLegacy, color);
            }

            return ByteSplicer.Combine(SetImageDensity(isHiDPI), BufferImage(image, isLegacy, color), WriteImageFromBuffer());
        }
    }
}
