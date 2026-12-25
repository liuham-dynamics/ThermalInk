using System;

namespace EscPos.NET.Imaging
{
    /// <summary>
    /// Resolves the default rasterizer. P0/PR-1 uses StbImageSharp; PR-2 adds automatic
    /// discovery of the optional EscPos.NET.Imaging (SkiaSharp) adapter here.
    /// </summary>
    public static class ImageRasterizerResolver
    {
        private static volatile IPrinterImageRasterizer _default = StbImageRasterizer.Shared;

        /// <summary>The rasterizer used when a command emitter does not set ImageRasterizer explicitly.</summary>
        public static IPrinterImageRasterizer Default
        {
            get => _default;
            set => _default = value ?? throw new ArgumentNullException(nameof(value));
        }

        public static void ResetToDefault() => _default = StbImageRasterizer.Shared;
    }
}
