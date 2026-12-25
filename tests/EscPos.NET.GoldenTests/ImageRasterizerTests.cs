using System;
using System.IO;
using EscPos.NET.Emitters;
using EscPos.NET.Imaging;
using Xunit;

namespace EscPos.NET.GoldenTests;

public class ImageRasterizerTests
{
    [Fact]
    public void PreRasterizedOverloadsMatchByteApi()
    {
        var bytes = File.ReadAllBytes(ImagePath("pd-logo-300.png"));
        var emitter = new EPSON();
        var bitmap = StbImageRasterizer.Shared.Rasterize(bytes, new ImageRasterOptions());

        Assert.Equal(emitter.PrintImage(bytes, true), emitter.PrintImage(bitmap, true));
        Assert.Equal(emitter.BufferImage(bytes), emitter.BufferImage(bitmap));
    }

    [Fact]
    public void ResizeOptionsControlBitmapDimensions()
    {
        var bytes = File.ReadAllBytes(ImagePath("pd-logo-300.png"));

        var w296 = StbImageRasterizer.Shared.Rasterize(bytes, new ImageRasterOptions { MaxWidth = 296 });
        Assert.Equal(296, w296.Width);
        Assert.Equal(95, w296.Height);

        var w303 = StbImageRasterizer.Shared.Rasterize(bytes, new ImageRasterOptions { MaxWidth = 303 });
        Assert.Equal(303, w303.Width);
        Assert.Equal(97, w303.Height);
    }

    [Fact]
    public void DimensionsOverLimitAreRejected()
    {
        var bytes = File.ReadAllBytes(ImagePath("pd-logo-300.png"));
        Assert.Throws<InvalidDataException>(() =>
            StbImageRasterizer.Shared.Rasterize(bytes, new ImageRasterOptions { MaxPixels = 100 }));
    }

    [Fact]
    public void WebPThrowsNotSupportedNamingAdapter()
    {
        var webp = new byte[]
        {
            0x52, 0x49, 0x46, 0x46, 0x04, 0x00, 0x00, 0x00,
            0x57, 0x45, 0x42, 0x50, 0x56, 0x50, 0x38, 0x20,
        };

        var ex = Assert.Throws<NotSupportedException>(() =>
            StbImageRasterizer.Shared.Rasterize(webp, new ImageRasterOptions()));
        Assert.Contains("EscPos.NET.Imaging", ex.Message);
    }

    [Fact]
    public void MalformedImageThrowsInvalidData()
    {
        var junk = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        Assert.Throws<InvalidDataException>(() =>
            StbImageRasterizer.Shared.Rasterize(junk, new ImageRasterOptions()));
    }

    [Fact]
    public void EmptyOrNullInputIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            StbImageRasterizer.Shared.Rasterize(Array.Empty<byte>(), new ImageRasterOptions()));
        Assert.Throws<ArgumentException>(() =>
            StbImageRasterizer.Shared.Rasterize(null, new ImageRasterOptions()));
    }

    private static string ImagePath(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "EscPos.NET.sln")))
            {
                return Path.Combine(dir.FullName, "samples", "EscPos.NET.ConsoleTest", "images", fileName);
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate EscPos.NET.sln above " + AppContext.BaseDirectory);
    }
}
