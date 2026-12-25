using EscPos.NET.Emitters;
using EscPos.NET.Utilities;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;

namespace EscPos.NET
{
    public abstract partial class BasePrinter : IPrinter, IDisposable
    {
        private bool disposed = false;
        private readonly object _loopLock = new object();
        private readonly PrinterStatusParser _statusParser = new PrinterStatusParser();

        private readonly CancellationTokenSource _readCancellationTokenSource = new CancellationTokenSource();
        private readonly CancellationTokenSource _writeCancellationTokenSource = new CancellationTokenSource();

        private Task _readLoopTask;
        private Task _writeLoopTask;
        private readonly int _maxBytesPerWrite = 15000; // max byte chunks to write at once.

        public PrinterStatusEventArgs Status { get; private set; } = new PrinterStatusEventArgs();

        public event EventHandler StatusChanged;
        public event EventHandler Disconnected;
        public event EventHandler Connected;
        public event EventHandler<PrinterErrorEventArgs> ErrorOccurred;

        protected BinaryWriter Writer { get; set; }

        protected BinaryReader Reader { get; set; }

        protected ConcurrentQueue<byte> ReadBuffer { get; set; } = new ConcurrentQueue<byte>();

        protected ConcurrentQueue<byte[]> WriteBuffer { get; set; } = new ConcurrentQueue<byte[]>();

        protected int BytesWrittenSinceLastFlush { get; set; } = 0;

        protected volatile bool IsConnected = true;

        public string PrinterName { get; protected set; }

        protected BasePrinter()
        {
            PrinterName = Guid.NewGuid().ToString();
        }

        protected BasePrinter(string printerName)
        {
            if (string.IsNullOrEmpty(printerName))
            {
                printerName = Guid.NewGuid().ToString();
            }
            PrinterName = printerName;
        }

        /// <summary>
        /// Starts the background read/write loops. Subclasses MUST call this only after
        /// their streams are open and assigned (never from the base constructor), so a failed
        /// constructor cannot leak running tasks.
        /// </summary>
        protected void StartBackgroundLoops()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(GetType().Name);
            }

            lock (_loopLock)
            {
                if (_writeLoopTask == null)
                {
                    _writeLoopTask = Task.Factory.StartNew(
                        () => WriteLongRunningTaskAsync(_writeCancellationTokenSource.Token),
                        _writeCancellationTokenSource.Token,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default).Unwrap();
                }

                if (_readLoopTask == null)
                {
                    _readLoopTask = Task.Factory.StartNew(
                        () => ReadLongRunningTaskAsync(_readCancellationTokenSource.Token),
                        _readCancellationTokenSource.Token,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default).Unwrap();
                }
            }

            Logging.Logger?.LogDebug("[{Function}]:[{PrinterName}] Background loops started", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
        }

        protected void InvokeConnect()
        {
            Task.Run(() => Connected?.Invoke(this, new ConnectionEventArgs() { IsConnected = true }));
        }

        protected void InvokeDisconnect()
        {
            Task.Run(() => Disconnected?.Invoke(this, new ConnectionEventArgs() { IsConnected = false }));
        }

        protected void RaiseError(string operation, Exception exception)
        {
            ErrorOccurred?.Invoke(this, new PrinterErrorEventArgs(operation, exception));
        }

        protected virtual void Reconnect()
        {
            // Implemented in NetworkPrinter (and opt-in SerialPrinter).
        }

        protected virtual async Task WriteLongRunningTaskAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (!IsConnected)
                {
                    continue;
                }

                try
                {
                    if (WriteBuffer.TryDequeue(out var nextBytes) && nextBytes?.Length > 0)
                    {
                        WriteToBinaryWriter(nextBytes);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logging.Logger?.LogError(ex, "[{Function}]:[{PrinterName}] Write loop error.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
                    RaiseError("Write", ex);
                }
            }
        }

        protected virtual async Task ReadLongRunningTaskAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var reader = Reader;
                if (reader == null || !IsConnected)
                {
                    try
                    {
                        await Task.Delay(100, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    continue;
                }

                try
                {
                    // SerialPort throws TimeoutException when ReadTimeout expires without data.
                    // Other streams (EchoStream, NetworkStream) block until data or close.
                    var b = reader.BaseStream.ReadByte();
                    if (b >= 0 && b <= 255)
                    {
                        ReadBuffer.Enqueue((byte)b);
                        DataAvailable();
                    }
                }
                catch (TimeoutException)
                {
                    // Normal poll timeout for serial/Bluetooth SPP ports.
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }

                    await DelayQuietlyAsync(50, cancellationToken).ConfigureAwait(false);
                }
                catch (IOException ex)
                {
                    Logging.Logger?.LogDebug(ex, "[{Function}]:[{PrinterName}] Read loop I/O exception.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
                    await DelayQuietlyAsync(50, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logging.Logger?.LogError(ex, "[{Function}]:[{PrinterName}] Read loop error.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
                    RaiseError("Read", ex);
                    await DelayQuietlyAsync(100, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private static async Task DelayQuietlyAsync(int milliseconds, CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(milliseconds, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        public virtual void Write(params byte[][] arrays)
        {
            Write(ByteSplicer.Combine(arrays));
        }

        public virtual void Write(byte[] bytes)
        {
            WriteBuffer.Enqueue(bytes);
        }

        protected virtual void WriteToBinaryWriter(byte[] bytes)
        {
            if (!IsConnected)
            {
                Logging.Logger?.LogInformation("[{Function}]:[{PrinterName}] Attempted to write but printer isn't connected. Attempting to reconnect...", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
                Reconnect();
            }

            if (!IsConnected)
            {
                Logging.Logger?.LogError("[{Function}]:[{PrinterName}] Unrecoverable connectivity error writing to printer.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
                throw new IOException("Unrecoverable connectivity error writing to printer.");
            }

            var writer = Writer;
            if (writer == null)
            {
                throw new IOException("Printer writer is not initialized.");
            }

            int bytePointer = 0;
            int bytesLeft = bytes.Length;
            bool hasFlushed = false;
            while (bytesLeft > 0)
            {
                int count = Math.Min(_maxBytesPerWrite, bytesLeft);
                try
                {
                    writer.Write(bytes, bytePointer, count);
                }
                catch (IOException e)
                {
                    Reconnect();
                    if (!IsConnected)
                    {
                        Logging.Logger?.LogError(e, "[{Function}]:[{PrinterName}] Unrecoverable connectivity error writing to printer.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
                    }

                    writer = Writer ?? throw new IOException("Printer writer is not available after reconnect attempt.", e);
                    writer.Write(bytes, bytePointer, count);
                }

                BytesWrittenSinceLastFlush += count;
                if (BytesWrittenSinceLastFlush >= 200)
                {
                    // Immediately trigger a flush before proceeding so the output buffer will not be delayed.
                    hasFlushed = true;
                    Flush(null, null);
                }

                bytePointer += count;
                bytesLeft -= count;
            }

            if (!hasFlushed)
            {
                Task.Run(async () => { await Task.Delay(50); Flush(null, null); });
            }
        }

        public virtual void Flush(object sender, ElapsedEventArgs e)
        {
            try
            {
                BytesWrittenSinceLastFlush = 0;
                Writer?.Flush();
            }
            catch (Exception ex)
            {
                Logging.Logger?.LogError(ex, "[{Function}]:[{PrinterName}] Flush threw exception.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
            }
        }

        /// <summary>
        /// Parses bytes from <see cref="ReadBuffer"/> and raises <see cref="StatusChanged"/> only
        /// for valid status frames (1-byte real-time DLE EOT responses or 4-byte ASB blocks).
        /// </summary>
        public virtual void DataAvailable()
        {
            while (ReadBuffer.TryDequeue(out var value))
            {
                foreach (var status in _statusParser.Append(value))
                {
                    Status = status;
                    Logging.Logger?.LogDebug("[{Function}]:[{PrinterName}] Valid printer status received.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName);
                    StatusChanged?.Invoke(this, status);
                }
            }
        }

        /// <summary>
        /// Sends a real-time online status request and waits for the next valid status frame.
        /// Works with both 1-byte DLE EOT replies (e.g. MTP-II 0x16) and 4-byte ASB replies.
        /// </summary>
        public async Task<PrinterStatusEventArgs> RequestOnlineStatusAsync(
            ICommandEmitter emitter,
            int timeoutMs = 2000,
            CancellationToken cancellationToken = default)
        {
            if (emitter == null)
            {
                throw new ArgumentNullException(nameof(emitter));
            }

            if (timeoutMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timeoutMs), "Timeout must be positive.");
            }

            var tcs = new TaskCompletionSource<PrinterStatusEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
            EventHandler handler = (_, e) => tcs.TrySetResult((PrinterStatusEventArgs)e);

            StatusChanged += handler;
            try
            {
                Write(emitter.RequestOnlineStatus());

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(timeoutMs);
                using (timeoutCts.Token.Register(() => tcs.TrySetCanceled(timeoutCts.Token)))
                {
                    try
                    {
                        return await tcs.Task.ConfigureAwait(false);
                    }
                    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new TimeoutException($"No valid printer status was received within {timeoutMs} ms.");
                    }
                }
            }
            finally
            {
                StatusChanged -= handler;
            }
        }

        ~BasePrinter()
        {
            Dispose(false);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void OverridableDispose() // Called only from Dispose(true). Dispose synchronous subclass resources here.
        {
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;

            if (!disposing)
            {
                return;
            }

            CancelQuietly(_readCancellationTokenSource, "read");
            CancelQuietly(_writeCancellationTokenSource, "write");

            try { Reader?.Close(); } catch (Exception e) { LogDispose("closing reader", e); }
            try { Reader?.Dispose(); } catch (Exception e) { LogDispose("disposing reader", e); }
            try { Writer?.Close(); } catch (Exception e) { LogDispose("closing writer", e); }
            try { Writer?.Dispose(); } catch (Exception e) { LogDispose("disposing writer", e); }
            try { OverridableDispose(); } catch (Exception e) { LogDispose("overridable dispose", e); }

            Task writeTask;
            Task readTask;
            lock (_loopLock)
            {
                writeTask = _writeLoopTask;
                readTask = _readLoopTask;
                _writeLoopTask = null;
                _readLoopTask = null;
            }

            WaitForLoop(writeTask, "write");
            WaitForLoop(readTask, "read");

            _readCancellationTokenSource.Dispose();
            _writeCancellationTokenSource.Dispose();
        }

        private void CancelQuietly(CancellationTokenSource cts, string operation)
        {
            try
            {
                cts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception e)
            {
                Logging.Logger?.LogDebug(e, "[{Function}]:[{PrinterName}] Dispose issue cancelling {Operation} loop.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, operation);
            }
        }

        private void WaitForLoop(Task task, string operation)
        {
            if (task == null)
            {
                return;
            }

            try
            {
                if (!task.Wait(2000))
                {
                    Logging.Logger?.LogWarning("[{Function}]:[{PrinterName}] {Operation} loop did not stop within 2 seconds of disposal.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, operation);
                }
            }
            catch (AggregateException e)
            {
                Logging.Logger?.LogDebug(e, "[{Function}]:[{PrinterName}] {Operation} loop ended with exception during disposal.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, operation);
            }
            catch (Exception e)
            {
                Logging.Logger?.LogDebug(e, "[{Function}]:[{PrinterName}] Dispose issue waiting for {Operation} loop.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, operation);
            }
        }

        private void LogDispose(string step, Exception e)
        {
            Logging.Logger?.LogDebug(e, "[{Function}]:[{PrinterName}] Dispose issue {Step}.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, step);
        }

        public PrinterStatusEventArgs GetStatus()
        {
            throw new NotImplementedException();
        }
    }
}
