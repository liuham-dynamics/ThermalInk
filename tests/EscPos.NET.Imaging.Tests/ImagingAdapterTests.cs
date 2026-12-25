using System;
using System.IO;
using System.Linq;
using EscPos.NET.Emitters;
using EscPos.NET.Imaging;
using SkiaSharp;
using Xunit;

namespace EscPos.NET.Imaging.Tests;

public class ImagingAdapterTests
{
    [Fact]
    public void AdapterIsAutoSelectedWhenReferenced()
    {
        Assert.IsType<SkiaSharpImageRasterizer>(ImageRasterizerResolver.Default);
        var emitter = new EPSON();
        Assert.IsType<SkiaSharpImageRasterizer>(emitter.ImageRasterizer);
    }

    [Fact]
    public void ExplicitOverrideWinsOverAutoSelection()
    {
        var emitter = new EPSON { ImageRasterizer = StbImageRasterizer.Shared };
        Assert.Same(StbImageRasterizer.Shared, emitter.ImageRasterizer);
    }

    [Fact]
    public void WebPIsDecodedThroughAdapterButRejectedByCoreStb()
    {
        var webp = CreateWebP();

        var emitter = new EPSON();
        var output = emitter.PrintImage(webp, true);
        Assert.NotEmpty(output);

        var bitmap = ImageRasterizerResolver.Default.Rasterize(webp, new ImageRasterOptions());
        Assert.Equal(16, bitmap.Width);
        Assert.Equal(16, bitmap.Height);

        var stbOnly = new EPSON { ImageRasterizer = StbImageRasterizer.Shared };
        var ex = Assert.Throws<NotSupportedException>(() => stbOnly.PrintImage(webp, true));
        Assert.Contains("EscPos.NET.Imaging", ex.Message);
    }

    [Fact]
    public void AdapterSharesPipelineGeometryWithStb()
    {
        var bytes = File.ReadAllBytes(ImagePath("pd-logo-300.png"));
        var viaSkia = new SkiaSharpImageRasterizer().Rasterize(bytes, new ImageRasterOptions { MaxWidth = 296 });
        var viaStb = StbImageRasterizer.Shared.Rasterize(bytes, new ImageRasterOptions { MaxWidth = 296 });

        Assert.Equal(viaStb.Width, viaSkia.Width);
        Assert.Equal(viaStb.Height, viaSkia.Height);
        Assert.Equal(viaStb.BytesPerRow, viaSkia.BytesPerRow);
        Assert.Equal(viaStb.Data.Length, viaSkia.Data.Length);
    }

    [Fact]
    public void SkiaHonorsLimitsAndRejectsMalformedData()
    {
        var bytes = File.ReadAllBytes(ImagePath("pd-logo-300.png"));

        Assert.Throws<InvalidDataException>(() =>
            new SkiaSharpImageRasterizer().Rasterize(bytes, new ImageRasterOptions { MaxPixels = 100 }));

        Assert.Throws<InvalidDataException>(() =>
            new SkiaSharpImageRasterizer().Rasterize(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, new ImageRasterOptions()));
    }

    [Fact]
    public void CoreAssemblyDoesNotReferenceSkiaSharpOrAdapter()
    {
        var refs = typeof(StbImageRasterizer).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
        Assert.DoesNotContain("SkiaSharp", refs);
        Assert.DoesNotContain("EscPos.NET.Imaging", refs);
    }

    private static byte[] CreateWebP()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(16, 16, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = SKColors.Black };
            canvas.DrawRect(4, 4, 8, 8, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Webp, 100);
        return data.ToArray();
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
