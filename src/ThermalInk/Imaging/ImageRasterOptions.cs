namespace ThermalInk.Imaging
{
    /// <summary>
    /// Options controlling image decoding, resizing and monochrome rasterization.
    /// The processing pipeline is fixed: fit/resize -> white background -> grayscale -> Stucki dither -> 1-bpp packing.
    /// </summary>
    public sealed class ImageRasterOptions
    {
        /// <summary>Maximum output width in pixels; null keeps the source width.</summary>
        public int? MaxWidth { get; set; }

        /// <summary>Maximum output height in pixels; null keeps the source height.</summary>
        public int? MaxHeight { get; set; }

        /// <summary>Luminance threshold (0..1). Pixels below the threshold become black. Default 0.5.</summary>
        public double Threshold { get; set; } = 0.5;

        /// <summary>Use Stucki error-diffusion dithering. When false, a plain threshold is applied.</summary>
        public bool Dither { get; set; } = true;

        /// <summary>Maximum accepted input or output pixel count. Default 16,000,000.</summary>
        public int MaxPixels { get; set; } = 16_000_000;

        /// <summary>Maximum accepted input or output dimension per side. Default 8192.</summary>
        public int MaxDimension { get; set; } = 8192;

        public ImageRasterOptions Clone() => (ImageRasterOptions)MemberwiseClone();
    }
}
