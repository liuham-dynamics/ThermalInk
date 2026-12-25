using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EscPos.NET.BluetoothLE
{
    /// <summary>
    /// BLE GATT printer transport exposed as a BasePrinter (works with the existing emitter, status API and write queue).
    /// Use <see cref="ConnectAsync(BlePrinterOptions, CancellationToken)"/> on Windows targets, or supply a custom
    /// <see cref="IBleGattTransport"/> for other platforms / tests.
    /// </summary>
    public sealed class BlePrinter : BasePrinter
    {
        private readonly IBleGattTransport _transport;
        private readonly BleGattReadStream _readStream;

        private BlePrinter(IBleGattTransport transport, BlePrinterOptions options)
            : base(options.PrinterName)
        {
            _transport = transport;
            _readStream = new BleGattReadStream(transport);
            var writeStream = new BleGattWriteStream(transport);

            Reader = new BinaryReader(_readStream, Encoding.UTF8, leaveOpen: true);
            Writer = new BinaryWriter(writeStream, Encoding.UTF8, leaveOpen: true);
            IsConnected = true;
            StartBackgroundLoops();
        }

        public string DeviceId => _transport.DeviceId;

        public string DeviceName => _transport.DeviceName;

        /// <summary>Connects using the built-in Windows BLE transport (requires a Windows target TFM).</summary>
        public static async Task<BlePrinter> ConnectAsync(BlePrinterOptions options, CancellationToken cancellationToken = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            options.Validate();
            if (string.IsNullOrWhiteSpace(options.DeviceId) && string.IsNullOrWhiteSpace(options.DeviceName))
            {
                throw new ArgumentException("Either DeviceId (recommended, from BluetoothLEPrinterDiscovery.FindDevicesAsync) or DeviceName must be provided.", nameof(options));
            }

            var transport = BleTransportFactory.Create();
            return await ConnectAsync(options, transport, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Connects using a caller-supplied transport (platform adapters, tests).</summary>
        public static async Task<BlePrinter> ConnectAsync(BlePrinterOptions options, IBleGattTransport transport, CancellationToken cancellationToken = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (transport == null)
            {
                throw new ArgumentNullException(nameof(transport));
            }

            options.Validate();
            await transport.ConnectAsync(options, cancellationToken).ConfigureAwait(false);
            try
            {
                return new BlePrinter(transport, options);
            }
            catch
            {
                transport.Dispose();
                throw;
            }
        }

        protected override void OverridableDispose()
        {
            _readStream.Dispose();
            _transport.Dispose();
        }
    }

    internal sealed class BleGattWriteStream : Stream
    {
        private readonly IBleGattTransport _transport;

        public BleGattWriteStream(IBleGattTransport transport)
        {
            _transport = transport;
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (count <= 0)
            {
                return;
            }

            var chunk = new byte[count];
            Buffer.BlockCopy(buffer, offset, chunk, 0, count);
            _transport.WriteAsync(chunk, CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    internal sealed class BleGattReadStream : Stream
    {
        private readonly IBleGattTransport _transport;
        private readonly BlockingCollection<byte> _queue = new BlockingCollection<byte>();

        public BleGattReadStream(IBleGattTransport transport)
        {
            _transport = transport;
            _transport.NotificationReceived += OnNotification;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        private void OnNotification(object sender, byte[] data)
        {
            if (data == null)
            {
                return;
            }

            try
            {
                foreach (var value in data)
                {
                    _queue.Add(value);
                }
            }
            catch (InvalidOperationException)
            {
                // Stream disposed.
            }
        }

        public override int ReadByte()
        {
            try
            {
                return _queue.Take();
            }
            catch (InvalidOperationException)
            {
                // CompleteAdding was called during dispose.
                return -1;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            var first = ReadByte();
            if (first < 0)
            {
                return 0;
            }

            buffer[offset] = (byte)first;
            var total = 1;
            while (total < count && _queue.TryTake(out var value))
            {
                buffer[offset + total] = value;
                total++;
            }

            return total;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _transport.NotificationReceived -= OnNotification;
                try { _queue.CompleteAdding(); } catch { }
                _queue.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
