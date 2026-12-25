# Third-Party Notices — ThermalInk 4.0.0

ThermalInk is distributed under the MIT License (see `LICENSE`). It depends on the following third-party packages.

## Runtime dependencies

| Package | Used by | Licence | Notes |
|---|---|---|---|
| Microsoft.Extensions.Logging.Abstractions 10.0.16 | ThermalInk | MIT | Logging abstraction (`ILogger`). |
| System.IO.Ports 10.0.16 | ThermalInk | MIT | Serial port / Bluetooth SPP transport. |
| StbImageSharp 2.30.16 | ThermalInk | Unlicense OR MIT | Pure-managed image decoding (PNG, JPEG, BMP, GIF first frame, TGA, PSD, HDR, PNM). |
| SkiaSharp 4.159.0 | ThermalInk.Imaging | MIT (Skia: BSD-3-Clause) | Broad-format image decoding, including WebP; platform-native Skia assets are supplied transitively per runtime identifier by SkiaSharp.NativeAssets.* packages. |
| Windows SDK projections (WinRT, via `net10.0-windows10.0.19041.0` / `net11.0-windows10.0.19041.0` TFM) | ThermalInk Windows asset | Microsoft Windows SDK terms | Used only for the BLE GATT transport (`Windows.Devices.Bluetooth`, `Windows.Storage.Streams`); not bundled into the package. |

## Sample / test-time dependencies (not shipped as library dependencies)

| Package | Used by | Licence |
|---|---|---|
| Microsoft.Extensions.Logging.Console 10.0.16 | samples/ThermalInk.ConsoleTest | MIT |
| xunit.v3 4.0.4 | tests | Apache-2.0 |
| Microsoft.Testing.Platform (transitive via xunit.v3) | tests | MIT |

## Removed dependencies

- **SixLabors.ImageSharp 2.1.3** (Apache-2.0) and the public `SixLabors.ImageSharp` extension class were removed in 4.0.0 because 2.x is unmaintained with unpatched advisories and 3.x/4.x use the Six Labors Split License (licence key required in 4.x).
- **SuperSimpleTcp 2.4.0** (MIT) was removed in favour of the BCL `System.Net.Sockets.TcpClient`.
- **Newtonsoft.Json 13.0.1** (MIT) was removed from ConsoleTest in favour of in-box `System.Text.Json`.
- **System.Text.Json 6.0.4** package and the full `Microsoft.Extensions.Logging` package were removed from the library.

## Attribution

ThermalInk is a community-maintained fork of ESC-POS.NET by Luke Paireepinart and contributors (https://github.com/lukevp/ESC-POS-.NET, MIT). ESC/POS is a protocol name of Seiko Epson Corporation; this project is not affiliated with or endorsed by Epson.

Licence texts for the packages above are available in their NuGet packages and project repositories. Redistributors must retain the applicable notices.
