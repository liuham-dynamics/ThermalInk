using EscPos.NET.Emitters;
using EscPos.NET.Utilities;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace EscPos.NET.UnitTest.GlobalTests
{
    public class NetworkPrinterTests
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        [Fact]
        public async Task ImmediateNetworkPrinter_GetOnlineStatus_SendsRequestAndReadsStatus()
        {
            using var cts = new CancellationTokenSource(Timeout);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var emitter = new EPSON();
            var expectedRequest = ByteSplicer.Combine(
                emitter.Initialize(), emitter.Enable(), emitter.RequestOnlineStatus());

            var serverTask = Task.Run(async () =>
            {
                using var server = await listener.AcceptTcpClientAsync(cts.Token);
                var stream = server.GetStream();
                var request = await ReadExactAsync(stream, expectedRequest.Length, cts.Token);
                await stream.WriteAsync(new byte[] { 0x16 }, cts.Token);
                return request;
            }, cts.Token);

            var printer = new ImmediateNetworkPrinter(new ImmediateNetworkPrinterSettings
            {
                ConnectionString = $"127.0.0.1:{port}",
                PrinterName = "immediate-status-test",
                ReceiveTimeoutMs = 5000,
            });

            var online = await printer.GetOnlineStatus(emitter).WaitAsync(Timeout);
            var request = await serverTask.WaitAsync(Timeout);

            Assert.True(online);
            Assert.Equal(expectedRequest, request);
            listener.Stop();
        }

        [Fact]
        public async Task ImmediateNetworkPrinter_WriteAsync_SendsExactPayload()
        {
            using var cts = new CancellationTokenSource(Timeout);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var payload = new byte[] { 0x1B, 0x40, 0x48, 0x65, 0x6C, 0x6C, 0x6F, 0x0A };

            var acceptTask = listener.AcceptTcpClientAsync(cts.Token).AsTask();
            var printer = new ImmediateNetworkPrinter(new ImmediateNetworkPrinterSettings
            {
                ConnectionString = $"127.0.0.1:{port}",
                PrinterName = "immediate-write-test",
                SendTimeoutMs = 5000,
            });

            var writeTask = printer.WriteAsync(payload);
            using var server = await acceptTask.WaitAsync(Timeout);
            var received = await ReadExactAsync(server.GetStream(), payload.Length, cts.Token);
            await writeTask.WaitAsync(Timeout);

            Assert.Equal(payload, received);
            listener.Stop();
        }

        [Fact]
        public async Task ImmediateNetworkPrinter_ReceiveTimeoutThrowsTimeoutException()
        {
            using var cts = new CancellationTokenSource(Timeout);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;

            var acceptTask = listener.AcceptTcpClientAsync(cts.Token).AsTask();
            var printer = new ImmediateNetworkPrinter(new ImmediateNetworkPrinterSettings
            {
                ConnectionString = $"127.0.0.1:{port}",
                PrinterName = "immediate-timeout-test",
                ReceiveTimeoutMs = 200,
            });

            var exception = await Assert.ThrowsAsync<TimeoutException>(() => printer.GetOnlineStatus(new EPSON()));
            Assert.Contains("timed out", exception.Message, StringComparison.OrdinalIgnoreCase);

            using var server = await acceptTask.WaitAsync(Timeout);
            listener.Stop();
        }

        [Fact]
        public async Task NetworkPrinter_WritesBytesAndReconnectsAfterDrop()
        {
            using var cts = new CancellationTokenSource(Timeout);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var firstPayload = new byte[] { 0x1B, 0x40, 0x41, 0x0A };
            var secondPayload = new byte[] { 0x1B, 0x40, 0x42, 0x43, 0x0A };

            var firstReceived = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondReceived = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

            var serverTask = Task.Run(async () =>
            {
                try
                {
                    using (var firstClient = await listener.AcceptTcpClientAsync(cts.Token))
                    {
                        firstReceived.TrySetResult(await ReadExactAsync(firstClient.GetStream(), firstPayload.Length, cts.Token));
                    }

                    // Closing the first client drops the connection; the printer must reconnect.
                    using var secondClient = await listener.AcceptTcpClientAsync(cts.Token);
                    secondReceived.TrySetResult(await ReadExactAsync(secondClient.GetStream(), secondPayload.Length, cts.Token));
                }
                catch (Exception ex)
                {
                    firstReceived.TrySetException(ex);
                    secondReceived.TrySetException(ex);
                }
            }, cts.Token);

            var printer = new NetworkPrinter(new NetworkPrinterSettings
            {
                ConnectionString = $"127.0.0.1:{port}",
                PrinterName = "persistent-network-test",
            });

            try
            {
                var disconnected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                printer.Disconnected += (_, __) => disconnected.TrySetResult(true);

                printer.Write(firstPayload);
                var first = await firstReceived.Task.WaitAsync(Timeout);
                Assert.Equal(firstPayload, first);

                await disconnected.Task.WaitAsync(Timeout);

                printer.Write(secondPayload);
                var second = await secondReceived.Task.WaitAsync(Timeout);
                Assert.Equal(secondPayload, second);

                await serverTask.WaitAsync(Timeout);
            }
            finally
            {
                printer.Dispose();
                listener.Stop();
            }
        }

        private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count, CancellationToken cancellationToken)
        {
            var buffer = new byte[count];
            var offset = 0;
            while (offset < count)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), cancellationToken);
                if (read <= 0)
                {
                    throw new EndOfStreamException("The socket closed before the expected bytes were received.");
                }

                offset += read;
            }

            return buffer;
        }
    }
}
