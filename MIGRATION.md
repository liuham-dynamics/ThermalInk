# ThermalInk 4.0.0 vs ESCPOS.NET 3.x — What Changed and How to Migrate

ThermalInk is a community-maintained fork of [ESC-POS.NET](https://github.com/lukevp/ESC-POS-.NET) (`ESCPOS_NET` 3.0.0). This document is the old-vs-new reference for developers integrating the library.

## At a glance

| Area | Old package (`ESCPOS_NET` 3.0.0 / upstream) | New package (`ThermalInk` 4.0.0) |
|---|---|---|
| Package IDs | `ESCPOS_NET` (single package) | **`ThermalInk`** (core) + optional **`ThermalInk.Imaging`** (max two packages for full features) |
| Assembly / namespaces | `ESCPOS_NET`, `ESCPOS_NET.Emitters`, … | **`ThermalInk`**, `ThermalInk.Emitters`, `ThermalInk.Imaging`, `ThermalInk.BluetoothLE`, … |
| Target frameworks | `netstandard2.0` library; samples/tests `net6.0` (out of support) | Libraries: `net10.0`, `net11.0` (+ `net10.0-windows10.0.19041.0`, `net11.0-windows10.0.19041.0` for BLE). Samples/tests: `net10.0`. `netstandard2.0` **dropped**. |
| Image library | `SixLabors.ImageSharp 2.1.3` (Apache-2.0; 12 advisories at review, no free patched 2.x; 3.x/4.x split licence + v4 licence key) | Built-in **`StbImageSharp 2.30.16`** (Unlicense OR MIT) + optional **`ThermalInk.Imaging`** using `SkiaSharp 4.159.0` (MIT) for WebP/broad formats, auto-selected when referenced |
| Serial transport | `SerialPrinter(portName, baudRate)` using `System.IO.Ports 6.0.0`; infinite default timeouts; no options; hard-coded `COM5` in docs/sample; constructor leaked tasks if open failed | `SerialPrinterOptions` (port, baud, data bits, parity, stop bits, handshake, DTR/RTS, timeouts, opt-in reconnect); finite timeouts; clear errors naming port; loops start only after open; port-discovery guidance (no default COM) |
| Network transport | `SuperSimpleTcp 2.4.0` wrapper; mutation of settings; timeout helper could leave operations/timers running; online check ignored zero-byte reads | BCL `TcpClient`/`NetworkStream` only; real cancellation/timeouts; settings not mutated; read length checked; loopback-tested reconnect |
| Bluetooth | Classic SPP via serial COM only; README claimed Bluetooth support but no BLE | Classic SPP unchanged via serial + **Windows BLE GATT transport** inside core (`BluetoothLE` namespace, WinRT) with device discovery, auto-probing known printer profiles, chunked writes, notifications (hardware validation of BLE pending on target unit) |
| Status handling | Fixed 4-byte ASB assumption; 1-byte `DLE EOT` replies misparsed; `StatusChanged` raised with blank status on invalid header; no awaitable status API | `PrinterStatusParser`: 1-byte real-time replies (e.g. MTP-II `0x16` = online) and validated 4-byte ASB; invalid/partial frames raise nothing; awaitable `RequestOnlineStatusAsync` added |
| Lifecycle / errors | `async void` loops started in base constructor; write CTS never cancelled; exceptions swallowed | Task-based loops started only after streams are ready; both CTSs cancelled and loops awaited with bound; `ErrorOccurred` event + logging |
| Samba | `SambaPrinter` wrote to a different stream than `Flush` read (likely produced empty jobs); no dispose override | Fixed single-stream buffering, overwrite copy, locking, temp cleanup, dispose, `FlushError` event, test |
| Removed / dead code | `VirtualPrinter` stub, unused `PrinterOptions` | Removed |
| Other dependencies | `Microsoft.Extensions.Logging 6.0.0`, `Microsoft.Extensions.Logging.Abstractions 6.0.1`, `System.Text.Json 6.0.4`, `SuperSimpleTcp 2.4.0`, `System.IO.Ports 6.0.0`, ImageSharp; samples: `Newtonsoft.Json 13.0.1`, `Logging.Console 6.0.0` | Core: `Microsoft.Extensions.Logging.Abstractions 10.0.16`, `StbImageSharp 2.30.16`, `System.IO.Ports 10.0.16` only. Imaging package: `SkiaSharp 4.159.0`. Samples: `Logging.Console 10.0.16`, in-box `System.Text.Json`. No ImageSharp, SuperSimpleTcp, Newtonsoft.Json, package `System.Text.Json`, full `Microsoft.Extensions.Logging` |
| Tests / tooling | xUnit 2.4.1 + VSTest, `Microsoft.NET.Test.Sdk 17.2.0`, `coverlet.collector 3.1.2`; no lock files/CI | **xUnit v3 4.0.4 + Microsoft Testing Platform**; central package management, lock files, NuGet audit gate (`NU1902/3/4` errors), golden image baseline + diff report, CI workflow prepared (Windows + Linux) |
| Documentation | Upstream README referred to `StartMonitoring()` (does not exist), default `COM5`, generic .NET Framework/.NET Core support | Rewritten README with install/targets/quick starts/BLE/status/encoding/troubleshooting; this migration guide; golden-baseline README; command-list coverage note |
| Distribution | Published on NuGet as `ESCPOS_NET` (unmaintained upstream since 2024) | Local/private packages (`ThermalInk`, `ThermalInk.Imaging`) version 4.0.0; published manually by the maintainer (package IDs verified free on NuGet at build time) |

## What stayed the same

- Core command generation concepts: `EPSON`/`BaseCommandEmitter`, `ICommandEmitter`, `ByteSplicer`, `DirectPrinter`, `MemoryPrinter`, `FilePrinter`.
- Public `byte[]` image methods `PrintImage(byte[] image, bool isHiDPI, bool isLegacy = false, int maxWidth = -1, int color = 1)` and `BufferImage(byte[] image, int maxWidth = -1, bool isLegacy = false, int color = 1)`.
- Receipt text, styles, alignment, code pages, barcodes, 2D codes, cash drawer, line spacing APIs.
- Serial SPP transport core: `new SerialPrinter("COM7", 115200)` still compiles and works; `SerialPrinterOptions` is the new configurable path.
- `RequestOnlineStatus` command bytes; `StatusChanged`, `Connected`, `Disconnected` event names.
- MIT licence for this library; public `ThermalInk` command emitters remain the same shape.

## Breaking changes and required migration steps

### 1. Package references and namespaces

Old:

```xml
<PackageReference Include="ESCPOS_NET" Version="3.0.0" />
```

New (local packages until published; two-package maximum):

```xml
<PackageReference Include="ThermalInk" Version="4.0.0" />
<PackageReference Include="ThermalInk.Imaging" Version="4.0.0" /> <!-- optional: WebP/broad formats -->
```

Update source usings:

```csharp
// old
using ESCPOS_NET;
using ESCPOS_NET.Emitters;

// new
using ThermalInk;
using ThermalInk.Emitters;
```

### 2. Target framework

`ESCPOS_NET 3.x` was `netstandard2.0`. `ThermalInk 4.0.0` requires **.NET 10 or later** (libraries target `net10.0;net11.0`, plus Windows TFMs for BLE). Applications on .NET Framework, .NET Core 2.x–3.1, .NET 5–9, Xamarin or Unity cannot consume 4.0.0.

### 3. Image printing

- `SixLabors.ImageSharp` and the public `SixLabors.ImageSharp` extension method `ToSingleBitPixelByteArray(...)` are **removed**. Replace direct calls with:

```csharp
using ThermalInk.Imaging;

PrinterBitmap bitmap = ImageRasterizerResolver.Default.Rasterize(bytes, new ImageRasterOptions { MaxWidth = 384 });
printer.Write(e.PrintImage(bitmap, isHiDPI: true));
```

- `e.PrintImage(byte[] ...)` / `e.BufferImage(byte[] ...)` remain unchanged and work with StbImageSharp formats: PNG, JPEG, BMP, GIF (first frame), TGA, PSD, HDR, PNM.
- **WebP** requires the second package `ThermalInk.Imaging` (SkiaSharp) — automatically used when installed. Core-only WebP/TIFF/SVG throw `NotSupportedException` naming `ThermalInk.Imaging`.
- Pipeline is fixed (resize → white composite → grayscale → Stucki dither @0.5 → 1-bpp pack); size/limit options: `MaxWidth`, `MaxHeight`, `Threshold`, `Dither`, `MaxPixels` (default 16,000,000), `MaxDimension` (default 8192).
- Output differs slightly from ImageSharp 2.1.3 (resampler/dither). The approved golden baseline and diff report are in `tests/golden/`.
- New API: `IPrinterImageRasterizer`, `StbImageRasterizer`, `SkiaSharpImageRasterizer`, `ImageRasterOptions`, `PrinterBitmap`, `ImageRasterizerResolver`; `BaseCommandEmitter.ImageRasterizer` / `ImageRasterOptions` properties; `PrinterBitmap` overloads on `PrintImage`/`BufferImage`.

### 4. Serial printer

- Recommended:

```csharp
using var printer = new SerialPrinter(new SerialPrinterOptions
{
    PortName = "COM7",          // enumerate SerialPort.GetPortNames(); do not hard-code
    BaudRate = 115200,
    // ReadTimeoutMs=250, WriteTimeoutMs=3000, OpenTimeoutMs=15000 defaults
    ReconnectOnFailure = false, // opt-in
});
```

- The old constructor `new SerialPrinter("COM7", 115200)` still exists.
- Defaults preserved (8-N-1, no handshake, DTR/RTS off); timeouts are now finite; open failures throw a descriptive `IOException`/`TimeoutException` (port name, likely cause, Bluetooth COM reassignment hint).
- Do not hard-code `COM5` (wrong on the test machine; Bluetooth COM ports change on re-pairing). The ConsoleTest sample lists `SerialPort.GetPortNames()` and has no default.
- Failed constructor no longer starts/leaks tasks; `Dispose` cancels loops and waits boundedly.

### 5. Status and monitoring

- There is no `StartMonitoring()`. The serial read loop starts after the port opens.
- Prefer:

```csharp
PrinterStatusEventArgs status = await printer.RequestOnlineStatusAsync(e, timeoutMs: 3000);
```

- `StatusChanged` now fires only for valid frames; it understands 1-byte real-time `DLE EOT` replies (MTP-II `0x16` online) and validated 4-byte ASB blocks; invalid/partial replies never raise a blank status.
- `ErrorOccurred` event (`PrinterErrorEventArgs` with `Operation`, `Exception`) reports background loop errors.
- Do not gate printing on `StatusChanged`; many printers do not send ASB.

### 6. Network printers

- `SuperSimpleTcp` removed. `NetworkPrinter` and `ImmediateNetworkPrinter` use BCL `TcpClient` with real cancellation/timeouts.
- `NetworkPrinter` starts a background connect/reconnect loop; dispose it (`using var`) when done.
- `ImmediateNetworkPrinter` no longer mutates the settings object; `GetOnlineStatus` returns `false` when no byte was read; connect/write/read timeouts throw `TimeoutException`.
- Default port remains `9100` when omitted from `ConnectionString`.

### 7. Bluetooth Low Energy (new)

- Added Windows-only BLE GATT transport inside core `ThermalInk` (no third package). Application must target a Windows TFM (`net10.0-windows10.0.19041.0` or `net11.0-windows10.0.19041.0`).
- API: `BluetoothLEPrinterDiscovery.FindDevicesAsync()`, `BleDeviceInfo`, `BlePrinter.ConnectAsync(BlePrinterOptions[, IBleGattTransport])`, `BlePrinterOptions`, `IBleGattTransport`.
- Auto-probed service profiles: `ff00` (write `ff02`, notify `ff01`), Microchip Transparent UART `49535343-fe7d-4ae5-8fa9-9fafd205e455` (write `49535343-8841-43f4-a8d4-ecbe34729bb3`, notify `49535343-1e4d-4bd9-ba61-23c647249616`), `18f0` (write `2af1`, notify `2af0`).
- Non-Windows targets or custom platforms: implement `IBleGattTransport` and pass it to `ConnectAsync(options, transport)`.
- Hardware note: transport logic is covered by fake-transport tests; `MTP-II_0EFC` was discovered on the test machine but was unreachable for end-to-end BLE verification (it must be powered and in range).

### 8. Samba / file / memory

- `SambaPrinter` now buffers into the same stream it flushes, copies atomically via temp file using overwrite, cleans up and implements disposal; `FlushError` event added.
- `FilePrinter` unchanged except lifecycle fix; `MemoryPrinter` unchanged except lifecycle fix.
- `VirtualPrinter` and unused `PrinterOptions` were removed.

### 9. Encoding

- Behaviour unchanged by default: when `e.Encoding` is `null`, characters map to their low byte (non-ASCII truncated).
- Set an Encoding matching the printer code table (example: `e.CodePage(CodePage.PC858_EURO); e.Encoding = Encoding.GetEncoding(858);` after `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`). Code page list is in the `CodePage` enum; for unsupported tables pass pre-encoded bytes via `printer.Write(byte[])`.

### 10. Tooling for contributors

- Requires .NET SDK **11.0.101** (`global.json`), central package management (`Directory.Packages.props`), `packages.lock.json`, NuGet audit as errors (`NU1902/1903/1904`).
- Tests: **xUnit v3 4.0.4 + Microsoft Testing Platform** (`global.json` sets `test.runner`), 3 test projects (unit/network/serial/status/Samba/BLE mocks; golden image; imaging adapter).
- Local package build: `dotnet pack src/ThermalInk/ThermalInk.csproj -c Release -o artifacts/nuget` and `dotnet pack src/ThermalInk.Imaging/ThermalInk.Imaging.csproj -c Release -o artifacts/nuget`.
- CI workflow `.github/workflows/ci.yml` prepared for Windows + Linux (no CI platform connected yet); Dependabot/Renovate not used (manual dependency updates).

## Security notes

- `SixLabors.ImageSharp 2.1.3` had 12 advisories (7 high, 5 medium) at review; the last 2.x release (2.1.13) still had 5 open advisories fixed only in the split-licensed 3.2.0. The replacement removes ImageSharp entirely.
- `System.Text.Json 6.0.4` had a high-severity advisory and was unused; removed.
- `SuperSimpleTcp` (2021 wrapper) and `Newtonsoft.Json 13.0.1` (sample-only) removed.
- Current dependency graph (core + `ThermalInk.Imaging`) reports no vulnerable packages; `NuGetAudit` warnings are errors in builds.

## More documentation

- [README.md](README.md) — installation, quick starts, images, status, BLE, troubleshooting.
- [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) — dependency licences and removed packages.
- [tests/golden/README.md](tests/golden/README.md) — image baseline, previews, update procedure.
- [tests/golden/image-diff-report.md](tests/golden/image-diff-report.md) — approved old-vs-new image pixel comparison.
- [command_list.md](command_list.md) — ESC/POS protocol coverage notes (not an API guide).
