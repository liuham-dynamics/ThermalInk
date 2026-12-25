using EscPos.NET.Emitters;
using EscPos.NET.Utils;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace EscPos.NET.UnitTest.GlobalTests
{
    public class SerialAndStatusTests
    {
        [Fact]
        public void RealTimePrinterStatus_0x16_ReportsOnline()
        {
            var parser = new PrinterStatusParser();
            var statuses = parser.Append(0x16);

            var status = Assert.Single(statuses);
            Assert.True(status.IsPrinterOnline);
            Assert.Null(status.IsPaperOut);
        }

        [Fact]
        public void RealTimePrinterStatus_0x12_ReportsOnline()
        {
            var parser = new PrinterStatusParser();
            var status = Assert.Single(parser.Append(0x12));
            Assert.True(status.IsPrinterOnline);
        }

        [Fact]
        public void AsbBlock_WaitsForFourBytesThenParses()
        {
            var parser = new PrinterStatusParser();
            Assert.Empty(parser.Append(0x10));
            Assert.Empty(parser.Append(0x00));
            Assert.Empty(parser.Append(0x00));

            var status = Assert.Single(parser.Append(0x00));
            Assert.True(status.IsPrinterOnline);
            Assert.False(status.IsPaperOut);
            Assert.False(status.IsCoverOpen);
        }

        [Fact]
        public void AsbBlock_HeaderFlagsAreDecoded()
        {
            var parser = new PrinterStatusParser();
            parser.Append(0x18); // header + offline bit
            parser.Append(0x02); // paper feed button pushed
            parser.Append(0x0F); // paper low bits (0,1) + paper out bits (2,3)
            var status = Assert.Single(parser.Append(0x00));

            Assert.False(status.IsPrinterOnline);
            Assert.True(status.IsPaperFeedButtonPushed);
            Assert.True(status.IsPaperLow);
            Assert.True(status.IsPaperOut);
        }

        [Fact]
        public void InvalidOrIncompleteFrames_DoNotRaiseStatus()
        {
            var parser = new PrinterStatusParser();
            Assert.Empty(parser.Append(0x00));
            Assert.Empty(parser.Append(0xFF));
            Assert.Empty(parser.Append(0x10)); // held as possible ASB header
            Assert.Empty(parser.Append(0x16)); // real-time status parsed while ASB is pending
        }

        [Fact]
        public async Task RequestOnlineStatusAsync_CompletesOnValidRealTimeReply()
        {
            using var printer = new FakeStatusPrinter();

            var statusTask = printer.RequestOnlineStatusAsync(new EPSON(), 3000);
            await Task.Delay(250);
            printer.Receive(0x16);

            var status = await statusTask.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(status.IsPrinterOnline);
            Assert.Equal(new byte[] { 0x10, 0x04, 0x01 }, printer.WrittenBytes.ToArray());
        }

        [Fact]
        public async Task RequestOnlineStatusAsync_TimesOutWithoutValidStatus()
        {
            using var printer = new MemoryPrinter();
            var exception = await Assert.ThrowsAsync<TimeoutException>(
                () => printer.RequestOnlineStatusAsync(new EPSON(), 150));

            Assert.Contains("150 ms", exception.Message);
        }

        [Fact]
        public void SerialPrinterOptions_DefaultsAreFiniteAndBackwardsCompatible()
        {
            var options = new SerialPrinterOptions { PortName = "COM7" };

            Assert.Equal(115200, options.BaudRate);
            Assert.Equal(8, options.DataBits);
            Assert.False(options.DtrEnable);
            Assert.False(options.RtsEnable);
            Assert.False(options.ReconnectOnFailure);
            Assert.True(options.ReadTimeoutMs > 0);
            Assert.True(options.WriteTimeoutMs > 0);
            Assert.True(options.OpenTimeoutMs > 0);
        }

        [Fact]
        public void SerialPrinterOptions_InvalidValuesAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new SerialPrinter(new SerialPrinterOptions()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SerialPrinter(new SerialPrinterOptions { PortName = "COM7", BaudRate = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SerialPrinter(new SerialPrinterOptions { PortName = "COM7", ReadTimeoutMs = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SerialPrinter(new SerialPrinterOptions { PortName = "COM7", OpenTimeoutMs = -1 }));
            Assert.Throws<ArgumentNullException>(() => new SerialPrinter((SerialPrinterOptions)null));
        }

        [Fact]
        public void SerialPrinter_OpenFailureThrowsClearIOExceptionNamingPort()
        {
            var exception = Assert.Throws<IOException>(() =>
                new SerialPrinter(new SerialPrinterOptions { PortName = "COM254", OpenTimeoutMs = 3000 }));

            Assert.Contains("COM254", exception.Message);
            Assert.Contains("Unable to open serial printer port", exception.Message);
            Assert.Contains("Bluetooth COM ports are reassigned", exception.Message);
        }

        private sealed class FakeStatusPrinter : BasePrinter
        {
            private readonly EchoStream _incoming = new EchoStream(16);
            private readonly MemoryStream _outgoing = new MemoryStream();

            public FakeStatusPrinter()
                : base("fake-status-printer")
            {
                Reader = new BinaryReader(_incoming);
                Writer = new BinaryWriter(_outgoing);
                StartBackgroundLoops();
            }

            public byte[] WrittenBytes
            {
                get
                {
                    lock (_outgoing)
                    {
                        return _outgoing.ToArray();
                    }
                }
            }

            public void Receive(params byte[] bytes) => _incoming.Write(bytes, 0, bytes.Length);
        }
    }
}
