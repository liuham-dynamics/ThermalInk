using EscPos.NET.BluetoothLE;
using EscPos.NET.Emitters;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace EscPos.NET.UnitTest.GlobalTests
{
    public class BluetoothLETests
    {
        [Fact]
        public async Task BlePrinter_WritesThroughTransportAndParsesStatusNotification()
        {
            var fake = new FakeBleTransport();
            using var printer = await BlePrinter.ConnectAsync(new BlePrinterOptions { PrinterName = "ble-test" }, fake);

            Assert.True(fake.Connected);
            Assert.Equal("fake-id", printer.DeviceId);

            var statusTask = printer.RequestOnlineStatusAsync(new EPSON(), 3000);
            await Task.Delay(250);
            Assert.Contains(fake.Writes, w => w.SequenceEqual(new byte[] { 0x10, 0x04, 0x01 }));

            fake.Notify(new byte[] { 0x16 });
            var status = await statusTask.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(status.IsPrinterOnline);
        }

        [Fact]
        public async Task BlePrinter_DisposeDisposesTransport()
        {
            var fake = new FakeBleTransport();
            var printer = await BlePrinter.ConnectAsync(new BlePrinterOptions(), fake);

            printer.Dispose();

            Assert.True(fake.Disposed);
        }

        [Fact]
        public async Task DefaultBleTransport_OnNonWindowsTarget_ThrowsWithGuidance()
        {
            var exception = await Assert.ThrowsAsync<PlatformNotSupportedException>(
                () => BlePrinter.ConnectAsync(new BlePrinterOptions { DeviceId = "any-device" }));

            Assert.Contains("windows", exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("IBleGattTransport", exception.Message);
        }

        [Fact]
        public async Task Discovery_OnNonWindowsTarget_ThrowsPlatformNotSupported()
        {
            await Assert.ThrowsAsync<PlatformNotSupportedException>(() => BluetoothLEPrinterDiscovery.FindDevicesAsync());
        }

        [Fact]
        public async Task BlePrinterOptions_InvalidValuesAreRejected()
        {
            var fake = new FakeBleTransport();

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => BlePrinter.ConnectAsync(new BlePrinterOptions { MaxWriteChunkSize = 10 }, fake));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => BlePrinter.ConnectAsync(new BlePrinterOptions { WriteTimeoutMs = 0 }, fake));
            await Assert.ThrowsAsync<ArgumentException>(
                () => BlePrinter.ConnectAsync(new BlePrinterOptions { AutoProbeServices = false }, fake));
        }

        private sealed class FakeBleTransport : IBleGattTransport
        {
            private readonly object _sync = new object();
            private readonly List<byte[]> _writes = new List<byte[]>();

            public bool Connected { get; private set; }

            public bool Disposed { get; private set; }

            public string DeviceId => "fake-id";

            public string DeviceName => "Fake BLE Printer";

            public byte[][] Writes
            {
                get
                {
                    lock (_sync)
                    {
                        return _writes.Select(w => w.ToArray()).ToArray();
                    }
                }
            }

            public event EventHandler<byte[]> NotificationReceived;

            public Task ConnectAsync(BlePrinterOptions options, CancellationToken cancellationToken)
            {
                Connected = true;
                return Task.CompletedTask;
            }

            public Task WriteAsync(byte[] data, CancellationToken cancellationToken)
            {
                lock (_sync)
                {
                    _writes.Add(data.ToArray());
                }

                return Task.CompletedTask;
            }

            public void Notify(byte[] data) => NotificationReceived?.Invoke(this, data);

            public void Dispose() => Disposed = true;
        }
    }
}
