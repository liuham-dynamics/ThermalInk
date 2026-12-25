using ThermalInk.Utils;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ThermalInk
{
    public class NetworkPrinterSettings
    {
        // Connection string is of the form printer_name:port or ip:port (port defaults to 9100)
        public string ConnectionString { get; set; }
        public EventHandler ConnectedHandler { get; set; }
        public EventHandler DisconnectedHandler { get; set; }
        public string PrinterName { get; set; }
    }

    /// <summary>
    /// Persistent network printer using <see cref="TcpClient"/> (BCL only).
    /// Connects on demand, forwards received bytes into the shared read buffer,
    /// and reconnects with a delay when the connection drops.
    /// </summary>
    public class NetworkPrinter : BasePrinter
    {
        private const int DefaultPort = 9100;
        private const int ConnectTimeoutMs = 5000;
        private const int ReconnectDelayMs = 250;

        private readonly NetworkPrinterSettings _settings;
        private readonly CancellationTokenSource _connectionCts = new CancellationTokenSource();
        private readonly EchoStream _readStream = new EchoStream(128);
        private readonly string _host;
        private readonly int _port;
        private TcpClient _client;
        private Task _connectionTask;

        public NetworkPrinter(NetworkPrinterSettings settings)
            : base(settings.PrinterName)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(settings.ConnectionString))
            {
                throw new ArgumentException("ConnectionString must be provided (host:port).", nameof(settings));
            }

            (_host, _port) = ParseConnectionString(settings.ConnectionString);

            if (settings.ConnectedHandler != null)
            {
                Connected += settings.ConnectedHandler;
            }

            if (settings.DisconnectedHandler != null)
            {
                Disconnected += settings.DisconnectedHandler;
            }

            IsConnected = false;
            Reader = new BinaryReader(_readStream);
            StartBackgroundLoops();
            _connectionTask = Task.Run(() => ConnectionLoopAsync(_connectionCts.Token));
        }

        private static (string Host, int Port) ParseConnectionString(string connectionString)
        {
            var parts = connectionString.Split(':');
            var host = parts[0];
            if (string.IsNullOrWhiteSpace(host))
            {
                throw new ArgumentException("ConnectionString host must not be empty.", nameof(connectionString));
            }

            if (parts.Length == 1)
            {
                return (host, DefaultPort);
            }

            if (parts.Length == 2 && int.TryParse(parts[1], out var port) && port > 0 && port <= 65535)
            {
                return (host, port);
            }

            throw new ArgumentException($"ConnectionString '{connectionString}' must be 'host:port' (for example '192.168.1.50:9100').", nameof(connectionString));
        }

        private async Task ConnectionLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient client = null;
                try
                {
                    client = new TcpClient();
                    using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        connectCts.CancelAfter(ConnectTimeoutMs);
                        await client.ConnectAsync(_host, _port, connectCts.Token).ConfigureAwait(false);
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        client.Dispose();
                        break;
                    }

                    _client = client;
                    var stream = client.GetStream();
                    Writer = new BinaryWriter(stream, new UTF8Encoding(false), leaveOpen: true);
                    IsConnected = true;
                    Logging.Logger?.LogInformation("[{Function}]:[{PrinterName}] Connected to network printer at {Host}:{Port}.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, _host, _port);
                    InvokeConnect();

                    await PumpReadsAsync(stream, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logging.Logger?.LogDebug(ex, "[{Function}]:[{PrinterName}] Network printer connection ended; will reconnect to {Host}:{Port}.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, _host, _port);
                }
                finally
                {
                    IsConnected = false;
                    try { client?.Dispose(); } catch { }
                    if (ReferenceEquals(_client, client))
                    {
                        _client = null;
                    }
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                InvokeDisconnect();
                Logging.Logger?.LogWarning("[{Function}]:[{PrinterName}] Network printer disconnected; reconnecting to {Host}:{Port}.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, _host, _port);

                try
                {
                    await Task.Delay(ReconnectDelayMs, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task PumpReadsAsync(Stream stream, CancellationToken cancellationToken)
        {
            var buffer = new byte[4096];
            while (!cancellationToken.IsCancellationRequested)
            {
                var count = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
                if (count <= 0)
                {
                    throw new IOException("The remote printer closed the connection.");
                }

                _readStream.Write(buffer, 0, count);
            }
        }

        protected override void Reconnect()
        {
            // Force the pump/connect loop to observe the failure and reconnect.
            try { _client?.Dispose(); } catch { }
        }

        protected override void OverridableDispose()
        {
            try { _connectionCts.Cancel(); } catch { }
            try { _client?.Dispose(); } catch { }
            try { _readStream.Close(); } catch { }
            try { _connectionCts.Dispose(); } catch { }
        }
    }
}
