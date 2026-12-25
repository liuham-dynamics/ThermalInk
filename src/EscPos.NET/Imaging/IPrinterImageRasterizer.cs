namespace EscPos.NET.Imaging
{
    /// <summary>
    /// Converts encoded image bytes (PNG, JPEG, BMP, GIF, ...) into a packed monochrome printer bitmap.
    /// </summary>
    public interface IPrinterImageRasterizer
    {
        PrinterBitmap Rasterize(byte[] encodedImage, ImageRasterOptions options);
    }
}
