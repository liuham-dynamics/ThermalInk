# EscPos.NET

Community-maintained ESC/POS library for .NET 10/11 (fork of ESC-POS.NET). It generates ESC/POS commands and talks to thermal receipt printers over serial/USB-serial, Bluetooth SPP, TCP, local files/memory and Samba shares.

## Packages — install at most two

| Package | Purpose |
|---|---|
| **`EscPos.NET`** | Core library: text, styles, barcodes, 2D codes, cash drawer, transports, status API, built-in image rasterizer (PNG, JPEG, BMP, GIF first frame, TGA, PSD, HDR, PNM via StbImageSharp). |
| **`EscPos.NET.Imaging`** | Optional second package (SkiaSharp). Adds WebP/broad-format decoding. Automatically selected when referenced; explicit `ImageRasterizer` still overrides. |

Installing both packages is the complete feature set. No other packages are required.

```powershell
dotnet add package EscPos.NET
dotnet add package EscPos.NET.Imaging   # optional: WebP/broad formats
```

Open source with NuGet: packages are built locally for manual publishing (`dotnet pack -c Release -o artifacts/nuget`).

## Target frameworks

- `EscPos.NET`: `net10.0`, `net11.0`, plus Windows-specific `net10.0-windows10.0.19041.0` / `net11.0-windows10.0.19041.0` assets for the built-in BLE GATT transport (WinRT).
- `EscPos.NET.Imaging`: `net10.0`, `net11.0`.
- Samples and tests: `net10.0`.
- `netstandard2.0` is no longer targeted (breaking change from ESCPOS_NET 3.0.0).

## Quick start

### Serial / USB-serial / Bluetooth SPP

Windows reassigns Bluetooth COM ports when a printer is paired or re-paired — never hard-code a port name. Enumerate ports and choose the one assigned to your printer (Windows Settings → Bluetooth & devices → Devices → More Bluetooth settings → COM Ports, or `Get-PnpDevice -Class Ports`).

```csharp
using EscPos.NET;
using EscPos.NET.Emitters;

// SerialPort.GetPortNames() lists available ports; COM7 is only an example.
var options = new SerialPrinterOptions
{
    PortName = "COM7",
    BaudRate = 115200,
    // Defaults preserve legacy SerialPort behaviour (8-N-1, no handshake, DTR/RTS off)
    // and add finite timeouts: ReadTimeoutMs=250, WriteTimeoutMs=3000, OpenTimeoutMs=15000.
    ReconnectOnFailure = false, // opt-in reconnect
};

using var printer = new SerialPrinter(options);
var e = new EPSON();

printer.Write(e.Initialize());
printer.Write(e.CenterAlign());
printer.Write(e.SetStyles(PrintStyle.Bold | PrintStyle.DoubleHeight));
printer.Write(e.PrintLine("EscPos.NET"));
printer.Write(e.SetStyles(PrintStyle.None));
printer.Write(e.LeftAlign());
printer.Write(e.PrintLine("Hello, receipt!"));
printer.Write(e.FeedLines(3));
```

Opening an unreachable/wrong port throws an `IOException` or `TimeoutException` naming the port and the Bluetooth COM-port reassignment hint. `SerialPrinter` starts its background read/write loops only after the port opens, so a failed constructor does not leak tasks.

### Network printers

```csharp
// One-shot connection per write (async, with connect/send/receive timeouts)
var immediate = new ImmediateNetworkPrinter(new ImmediateNetworkPrinterSettings
{
    ConnectionString = "192.168.1.50:9100",
    PrinterName = "KitchenPrinter",
    ConnectTimeoutMs = 5000,
    SendTimeoutMs = 3000,
    ReceiveTimeoutMs = 3000,
});
await immediate.WriteAsync(e.PrintLine("Order #123"));

// Persistent connection with automatic reconnect and Connected/Disconnected events
var persistent = new NetworkPrinter(new NetworkPrinterSettings
{
    ConnectionString = "192.168.1.50:9100",
    PrinterName = "FrontCounter",
});
persistent.Write(e.PrintLine("Ready"));
```

Both use BCL `TcpClient` (SuperSimpleTcp removed in 4.0.0). No background connection loops run unless a `NetworkPrinter` is created.

### In-memory / file / Samba

```csharp
var memory = new MemoryPrinter();
memory.Write(e.PrintLine("capture me"));
byte[] commandBytes = memory.GetAllData();

var filePrinter = new FilePrinter("/dev/usb/lp0");          // Linux USB printer device file
var samba = new SambaPrinter(@"C:\Temp\escpos-staging", @"\\server\receipt-printer");
```

`SambaPrinter` buffers a complete job in memory and copies it to the share on flush (after ~50 ms idle or ≥ 200 bytes).

## Images

```csharp
using EscPos.NET.Imaging;

// Decoded by the resolved rasterizer (StbImageSharp by default; SkiaSharp when EscPos.NET.Imaging is installed)
printer.Write(e.PrintImage(File.ReadAllBytes("logo.png"), isHiDPI: true));
printer.Write(e.PrintImage(File.ReadAllBytes("photo.jpg"), isHiDPI: true, maxWidth: 384));

// Pre-rasterized input: no image decoder needed
PrinterBitmap bitmap = ImageRasterizerResolver.Default.Rasterize(
    File.ReadAllBytes("logo.png"),
    new ImageRasterOptions { MaxWidth = 384 });
printer.Write(e.PrintImage(bitmap, isHiDPI: true));

// Explicit override (example: force a specific rasterizer)
var exposer = new EPSON { ImageRasterizer = new SkiaSharpImageRasterizer() };
```

- Fixed pipeline: fit/resize (aspect-preserving) → composite on white → grayscale → Stucki dither (threshold 0.5) → 1-bpp packing. GIF uses the first frame.
- Limits (configurable on `ImageRasterOptions` or `e.ImageRasterOptions`): **16,000,000 pixels**, **8192 px per side**.
- With core only, WebP/TIFF/SVG throw `NotSupportedException` naming `EscPos.NET.Imaging`. With both packages, WebP and broad formats are decoded automatically.
- Scale/dither output differs slightly from the old ImageSharp pipeline; see `tests/golden/image-diff-report.md`.

## Status

```csharp
using var printer = new SerialPrinter(new SerialPrinterOptions { PortName = "COM7" });

// Awaitable request/response (works with 1-byte DLE EOT replies such as MTP-II 0x16 and 4-byte ASB frames)
PrinterStatusEventArgs status = await printer.RequestOnlineStatusAsync(e, timeoutMs: 3000);
Console.WriteLine($"Online: {status.IsPrinterOnline}, Paper out: {status.IsPaperOut}");

// Or observe validated status events (no events are raised for invalid/partial frames)
printer.StatusChanged += (_, s) =>
{
    var st = (PrinterStatusEventArgs)s;
    Console.WriteLine($"online={st.IsPrinterOnline} paperOut={st.IsPaperOut} coverOpen={st.IsCoverOpen}");
};
printer.ErrorOccurred += (_, err) => Console.WriteLine($"{err.Operation}: {err.Exception.Message}");
```

There is no `StartMonitoring()` method. Do not gate printing on `StatusChanged`; many printers (including the tested MTP-II) reply to `DLE EOT` with a single byte and do not send Automatic Status Back frames. Use `RequestOnlineStatusAsync` when you need status.

### MTP-II / Bluetooth notes

- Classic Bluetooth SPP printers appear as a Windows COM port. Bluetooth COM ports are reassigned on pairing/re-pairing; the old sample's hard-coded `COM5` was wrong on the test machine (working `MTP-II_7B2F` was `COM7`).
- `SerialPrinter` handles 1-byte real-time status (`0x16` = online) and 4-byte ASB blocks.
- BLE GATT printers are supported on Windows (inside core `EscPos.NET`, preserving the two-package cap) — see below. Other platforms can implement `IBleGattTransport` and call `BlePrinter.ConnectAsync(options, transport)`.

## Bluetooth Low Energy (BLE GATT) — Windows targets

Add a Windows TFM to your application (`net10.0-windows10.0.19041.0` or `net11.0-windows10.0.19041.0`) so NuGet selects the core package's Windows asset with the WinRT BLE implementation.

```csharp
using EscPos.NET.BluetoothLE;
using EscPos.NET.Emitters;

// 1. Discover BLE devices; let the user pick one and persist its DeviceId
IReadOnlyList<BleDeviceInfo> devices = await BluetoothLEPrinterDiscovery.FindDevicesAsync();
BleDeviceInfo target = devices.First(d => d.Name == "MTP-II_0EFC");

// 2. Connect (ConnectAsync auto-probes known printer GATT profiles)
using BlePrinter printer = await BlePrinter.ConnectAsync(new BlePrinterOptions
{
    DeviceId = target.Id,          // persist this ID; preferred over name
    DeviceName = target.Name,
    // MaxWriteChunkSize = 20,     // BLE default ATT payload
    // ConnectTimeoutMs = 15000, WriteTimeoutMs = 5000
    // For an unknown device: AutoProbeServices = false + ServiceUuid / WriteCharacteristicUuid / NotifyCharacteristicUuid
});

var e = new EPSON();
var status = await printer.RequestOnlineStatusAsync(e, timeoutMs: 3000);
printer.Write(e.PrintLine("Hello over BLE"));
```

- Auto-probed profiles (in order): vendor `ff00` (write `ff02`, notify `ff01`), Microchip Transparent UART `49535343-fe7d-4ae5-8fa9-9fafd205e455` (write `49535343-8841-43f4-a8d4-ecbe34729bb3`, notify `49535343-1e4d-4bd9-ba61-23c647249616`), and `18f0` (write `2af1`, notify `2af0`). The cached GATT map of `MTP-II_0EFC` includes all three service families plus `fee7` and `e7810a71-…`; pass explicit UUIDs if a device needs a different pair.
- BLE notices are fed into the same `BasePrinter` read buffer, so `RequestOnlineStatusAsync`, `StatusChanged`, `ErrorOccurred` and the standard emitters work unchanged.
- `BlePrinter.ConnectAsync(new BlePrinterOptions { DeviceId = "..." }, customTransport)` accepts any `IBleGattTransport` implementation (Android, iOS, macOS, Linux/BlueZ, or tests). On non-Windows target frameworks the built-in transport and discovery throw `PlatformNotSupportedException` with guidance.
- Hardware validation note: the Windows BLE code path compiles and its transport logic is covered with a fake `IBleGattTransport`; end-to-end BLE printing on `MTP-II_0EFC` still requires the unit powered and in range (it was unavailable during development). Classic SPP over COM remains the tested path for the attached MTP-II printers.

## Text encoding

When `e.Encoding` is `null`, `Print`/`PrintLine` keep the legacy behaviour of mapping each `char` to its low byte. For non-ASCII text set an encoding that matches your printer code page (e.g. `e.Encoding = Encoding.GetEncoding("GBK")`; on .NET call `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` first) and select the matching `e.CodePage(CodePage....)`.

## Breaking changes from ESCPOS_NET 3.0.0

- Package, assembly and namespaces renamed: `ESCPOS_NET` → **`EscPos.NET`** (e.g. `using EscPos.NET.Emitters;`). The second package is `EscPos.NET.Imaging`.
- `netstandard2.0` dropped; library targets `net10.0;net11.0`.
- `SixLabors.ImageSharp` and the public `SixLabors.ImageSharp` `ToSingleBitPixelByteArray` extension removed; new `EscPos.NET.Imaging` types (`IPrinterImageRasterizer`, `PrinterBitmap`, `ImageRasterOptions`, `StbImageRasterizer`, `ImageRasterizerResolver`) and `PrinterBitmap` overloads added.
- `SuperSimpleTcp`, package `System.Text.Json`, full `Microsoft.Extensions.Logging` (library) and `Newtonsoft.Json` (sample) removed.
- `SerialPrinter` timeouts are finite by default (`ReadTimeoutMs=250`, `WriteTimeoutMs=3000`, `OpenTimeoutMs=15000`); use `SerialPrinterOptions` for DTR/RTS, handshake, reconnect, etc.
- `VirtualPrinter` and unused `PrinterOptions` removed. `SambaPrinter` now actually writes its buffered job.
- `BasePrinter` no longer starts loops in its constructor; `ErrorOccurred` added; `RequestOnlineStatusAsync` added; status parsing fixed for single-byte replies.
- Windows-targeted BLE GATT transport added (`EscPos.NET.BluetoothLE`: `BlePrinter`, `BluetoothLEPrinterDiscovery`, `IBleGattTransport`); deferred from the initial 4.0.0 package notes and now included in the core package's Windows TFM.
- `nuget.exe` removed from the repository.

## Build, test and pack

```powershell
dotnet restore EscPos.NET.sln --locked-mode
dotnet build EscPos.NET.sln -c Release --no-restore
dotnet test EscPos.NET.sln -c Release --no-build      # xUnit v3 + Microsoft Testing Platform (see global.json)
dotnet pack src/EscPos.NET/EscPos.NET.csproj -c Release -o artifacts/nuget
dotnet pack src/EscPos.NET.Imaging/EscPos.NET.Imaging.csproj -c Release -o artifacts/nuget
```

Requires .NET SDK 11.0.101 (pinned in `global.json`). NuGet audit warnings `NU1902/NU1903/NU1904` are errors.

## Project layout

```
src/EscPos.NET/                  core library + built-in imaging
src/EscPos.NET.Imaging/          SkiaSharp adapter package
samples/EscPos.NET.ConsoleTest/  interactive sample
samples/EscPos.NET.TCPPrintServerTest/  tiny loopback echo server sample
tests/EscPos.NET.UnitTest/       unit, network loopback, serial/status, Samba tests
tests/EscPos.NET.GoldenTests/    image golden baseline + rasterizer tests
tests/EscPos.NET.Imaging.Tests/  SkiaSharp adapter tests
tests/golden/                    baseline, previews (PBM), image-diff-report.md
```

## License

MIT — see `LICENSE`. Third-party notices are in `THIRD-PARTY-NOTICES.md`. EscPos.NET is a community fork of ESC-POS.NET by Luke Paireepinart and contributors and is not affiliated with or endorsed by Epson. ESC/POS is a protocol name of Seiko Epson Corporation.
