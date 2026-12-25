# Third-Party Notices — EscPos.NET

This project would not be possible without the following third-party software.
The list is updated as dependencies change (finalized in PR-5).

## Direct runtime dependencies

| Package | Used by | Licence | Notes |
|---|---|---|---|
| Microsoft.Extensions.Logging.Abstractions | EscPos.NET | MIT | Logging abstraction (`ILogger`). |
| System.IO.Ports | EscPos.NET | MIT | Serial port / Bluetooth SPP transport. |
| StbImageSharp | EscPos.NET | Unlicense OR MIT | Pure-managed image decoding (PNG, JPEG, BMP, GIF first frame, TGA, PSD, HDR, PNM). |
| SkiaSharp (planned, `EscPos.NET.Imaging` package in PR-2) | EscPos.NET.Imaging | MIT (Skia: BSD-3-Clause) | Broad-format image decoding (WebP and others); native assets included per platform. |
| SuperSimpleTcp | EscPos.NET (removed in PR-3) | MIT | Legacy network transport; to be replaced by BCL `TcpClient`. |

## Build / test / sample-time dependencies

| Package | Used by | Licence |
|---|---|---|
| Microsoft.Extensions.Logging.Console (upgraded in PR-3) | samples/EscPos.NET.ConsoleTest | MIT |
| Newtonsoft.Json (removed in PR-3) | samples/EscPos.NET.ConsoleTest | MIT |
| xunit / xunit.v3, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk, coverlet.collector (upgraded/migrated in PR-3) | tests | Apache-2.0 / MIT |

## Removed dependencies

- **SixLabors.ImageSharp 2.1.3** (Apache-2.0) and the `SixLabors.ImageSharp` extension class were removed in PR-1 because 2.x is unmaintained with unpatched advisories and 3.x/4.x use the Six Labors Split License.

Third-party licence texts are available at their respective package/project URLs; include package licence files in release distributions as required.
