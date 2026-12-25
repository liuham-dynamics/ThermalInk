using System;
using System.IO;
using System.Reflection;

namespace ThermalInk.Imaging
{
    /// <summary>
    /// Resolves the default rasterizer. StbImageSharp is the built-in default; when the
    /// optional ThermalInk.Imaging (SkiaSharp) assembly is present in the application,
    /// its <see cref="SkiaSharpImageRasterizer"/> (or any IPrinterImageRasterizer named
    /// ThermalInk.Imaging.SkiaSharpImageRasterizer) is selected automatically.
    /// Explicit per-emitter overrides via BaseCommandEmitter.ImageRasterizer still win.
    /// </summary>
    public static class ImageRasterizerResolver
    {
        private static volatile IPrinterImageRasterizer _default = DiscoverDefault();

        /// <summary>The rasterizer used when a command emitter does not set ImageRasterizer explicitly.</summary>
        public static IPrinterImageRasterizer Default
        {
            get => _default;
            set => _default = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Resets the default back to auto-discovery (SkiaSharp adapter if present, otherwise StbImageSharp).</summary>
        public static void ResetToDefault() => _default = DiscoverDefault();

        private static IPrinterImageRasterizer DiscoverDefault()
        {
            try
            {
                var assembly = Assembly.Load(new AssemblyName("ThermalInk.Imaging"));
                var type = assembly.GetType("ThermalInk.Imaging.SkiaSharpImageRasterizer", throwOnError: false);
                if (type != null && typeof(IPrinterImageRasterizer).IsAssignableFrom(type))
                {
                    if (Activator.CreateInstance(type) is IPrinterImageRasterizer instance)
                    {
                        return instance;
                    }
                }
            }
            catch (Exception)
            {
                // Adapter not present or native SkiaSharp assets unavailable: fall back to the pure-managed default.
            }

            return StbImageRasterizer.Shared;
        }
    }
}
