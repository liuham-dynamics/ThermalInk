using ThermalInk.Emitters;
using ThermalInk.Printers;
using ThermalInk.Utilities;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace ThermalInk
{
    public class ImmediateNetworkPrinterSettings
    {
        // Connection string is of the form ip:port, hostname:port, or hostname (port defaults to 9100)
        public string ConnectionString { get; set; }
        public uint? ReceiveTimeoutMs { get; set; }
        public uint? SendTimeoutMs { get; set; }
        public uint? ConnectTimeoutMs { get; set; }
        public string PrinterName { get; set; }
    }

    public class ImmediateNetworkPrinter : IImmediatePrinter
    {
        private const int DefaultPort = 9100;
        private const int DefaultTimeoutMs = 3000;
        private const int DefaultConnectTimeoutMs = 5000;

        private readonly ImmediateNetworkPrinterSettings _settings;
        private readonly int _receiveTimeoutMs;
        private readonly int _sendTimeoutMs;
        private readonly int _connectTimeoutMs;
        private readonly string _host;
        private readonly int _port;

        public ImmediateNetworkPrinter(ImmediateNetworkPrinterSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(settings.ConnectionString))
            {
                throw new ArgumentException("ConnectionString must be provided (host:port).", nameof(settings));
            }

            _receiveTimeoutMs = ToTimeout(settings.ReceiveTimeoutMs, DefaultTimeoutMs);
            _sendTimeoutMs = ToTimeout(settings.SendTimeoutMs, DefaultTimeoutMs);
            _connectTimeoutMs = ToTimeout(settings.ConnectTimeoutMs, DefaultConnectTimeoutMs);

            var parts = settings.ConnectionString.Split(':');
            _host = parts[0];
            if (string.IsNullOrWhiteSpace(_host))
            {
                throw new ArgumentException("ConnectionString host must not be empty.", nameof(settings));
            }

            if (parts.Length == 1)
            {
                _port = DefaultPort;
            }
            else if (parts.Length == 2 && int.TryParse(parts[1], out var port) && port > 0 && port <= 65535)
            {
                _port = port;
            }
            else
            {
                throw new ArgumentException($"ConnectionString '{settings.ConnectionString}' must be 'host:port' (for example '192.168.1.50:9100').", nameof(settings));
            }
        }

        private static int ToTimeout(uint? value, int defaultValue) =>
            !value.HasValue || value.Value == 0 ? defaultValue : (int)Math.Min(value.Value, int.MaxValue);

        private async Task<TcpClient> ConnectAsync()
        {
            var client = new TcpClient();
            try
            {
                await WithTimeoutAsync(async cancellationToken =>
                {
                    await client.ConnectAsync(_host, _port, cancellationToken).ConfigureAwait(false);
                    return true;
                }, _connectTimeoutMs, CancellationToken.None).ConfigureAwait(false);
                return client;
            }
            catch (Exception e)
            {
                Logging.Logger?.LogError(e, "[{Function}]:[{PrinterName}] Unable to connect to printer at {Host}:{Port}.", $"{this}.{MethodBase.GetCurrentMethod().Name}", _settings.PrinterName, _host, _port);
                client.Dispose();
                throw;
            }
        }

        public async Task<bool> GetOnlineStatus(ICommandEmitter emitter)
        {
            return await GetOnlineStatus(emitter, null).ConfigureAwait(false);
        }

        public async Task<bool> GetOnlineStatus(ICommandEmitter emitter, TcpClient client)
        {
            if (emitter == null)
            {
                throw new ArgumentNullException(nameof(emitter));
            }

            var didCreateClient = client == null;
            var activeClient = client ?? await ConnectAsync().ConfigureAwait(false);
            try
            {
                var stream = activeClient.GetStream();

                var request = ByteSplicer.Combine(
                    emitter.Initialize(),
                    emitter.Enable(),
                    emitter.RequestOnlineStatus());

                await WriteCoreAsync(stream, request).ConfigureAwait(false);

                var response = new byte[1];
                var bytesRead = await WithTimeoutAsync(
                    async cancellationToken => await stream.ReadAsync(response.AsMemory(0, 1), cancellationToken).ConfigureAwait(false),
                    _receiveTimeoutMs,
                    CancellationToken.None).ConfigureAwait(false);

                return bytesRead == 1 && (response[0] & 0x08) == 0;
            }
            finally
            {
                if (didCreateClient)
                {
                    activeClient.Dispose();
                }
            }
        }

        public async Task WriteAsync(byte[] bytes)
        {
            await WriteAsync(bytes, client: null).ConfigureAwait(false);
        }

        public async Task WriteAsync(params byte[][] arrays)
        {
            await WriteAsync(bytes: ByteSplicer.Combine(arrays), client: null).ConfigureAwait(false);
        }

        public async Task WriteAsync(byte[] bytes, TcpClient client)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            var didCreateClient = client == null;
            var activeClient = client ?? await ConnectAsync().ConfigureAwait(false);
            try
            {
                await WriteCoreAsync(activeClient.GetStream(), bytes).ConfigureAwait(false);
            }
            finally
            {
                if (didCreateClient)
                {
                    activeClient.Dispose();
                }
            }
        }

        private async Task WriteCoreAsync(Stream stream, byte[] bytes)
        {
            await WithTimeoutAsync(async cancellationToken =>
            {
                await stream.WriteAsync(bytes.AsMemory(0, bytes.Length), cancellationToken).ConfigureAwait(false);
                return true;
            }, _sendTimeoutMs, CancellationToken.None).ConfigureAwait(false);
        }

        private static async Task<T> WithTimeoutAsync<T>(Func<CancellationToken, Task<T>> operation, int timeoutMs, CancellationToken cancellationToken)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeoutMs);
            try
            {
                return await operation(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"The network printer operation timed out after {timeoutMs} ms.");
            }
        }
    }
}
