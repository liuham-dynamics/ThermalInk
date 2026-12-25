using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.IO.Ports;
using System.Reflection;
using System.Threading;

namespace ThermalInk
{
    /// <summary>
    /// Serial / USB-serial / Bluetooth SPP printer transport.
    /// Opens the configured port with finite timeouts and starts background loops only after a successful open.
    /// </summary>
    public class SerialPrinter : BasePrinter
    {
        private readonly SerialPrinterOptions _options;
        private readonly object _reconnectLock = new object();
        private SerialPort _serialPort;

        public SerialPrinter(string portName, int baudRate)
            : this(new SerialPrinterOptions { PortName = portName, BaudRate = baudRate })
        {
        }

        public SerialPrinter(SerialPrinterOptions options)
            : base(options?.PrinterName)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            try
            {
                OpenPort();
            }
            catch
            {
                try { _serialPort?.Dispose(); } catch { }
                _serialPort = null;
                throw;
            }

            IsConnected = true;
            StartBackgroundLoops();
        }

        private void OpenPort()
        {
            _options.Validate();

            var port = new SerialPort(
                _options.PortName,
                _options.BaudRate,
                _options.Parity,
                _options.DataBits,
                _options.StopBits)
            {
                Handshake = _options.Handshake,
                DtrEnable = _options.DtrEnable,
                RtsEnable = _options.RtsEnable,
                ReadTimeout = _options.ReadTimeoutMs,
                WriteTimeout = _options.WriteTimeoutMs,
            };

            Exception openError = null;
            var thread = new Thread(() =>
            {
                try
                {
                    port.Open();
                }
                catch (Exception ex)
                {
                    openError = ex;
                }
            })
            {
                IsBackground = true,
                Name = $"ThermalInk.Open({_options.PortName})",
            };

            thread.Start();
            if (!thread.Join(_options.OpenTimeoutMs))
            {
                try { port.Dispose(); } catch { }
                throw new TimeoutException(
                    $"Opening serial printer port '{_options.PortName}' did not complete within {_options.OpenTimeoutMs} ms. " +
                    "The device may be powered off, out of range, or the COM port may be stale. Windows Bluetooth COM ports are " +
                    "reassigned when devices are paired/re-paired; verify the port in Windows Settings > Bluetooth & devices > " +
                    "Devices > More Bluetooth settings > COM Ports (or `Get-PnpDevice -Class Ports`).");
            }

            if (openError != null)
            {
                try { port.Dispose(); } catch { }
                throw new IOException(
                    $"Unable to open serial printer port '{_options.PortName}'. {openError.Message} " +
                    "Verify the COM port matches the paired printer (Windows Bluetooth COM ports are reassigned when devices are re-paired) " +
                    "and that no other application is using the port.",
                    openError);
            }

            _serialPort = port;
            Writer = new BinaryWriter(port.BaseStream);
            Reader = new BinaryReader(port.BaseStream);
        }

        private void DisposePort()
        {
            try { Writer?.Close(); } catch { }
            try { Writer?.Dispose(); } catch { }
            try { Reader?.Close(); } catch { }
            try { Reader?.Dispose(); } catch { }
            try { _serialPort?.Close(); } catch { }
            try { _serialPort?.Dispose(); } catch { }
            _serialPort = null;
            Writer = null;
            Reader = null;
        }

        protected override void Reconnect()
        {
            if (!_options.ReconnectOnFailure)
            {
                IsConnected = false;
                return;
            }

            lock (_reconnectLock)
            {
                try
                {
                    Logging.Logger?.LogWarning("[{Function}]:[{PrinterName}] Reconnecting serial printer port {PortName}...", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, _options.PortName);
                    DisposePort();
                    if (_options.ReconnectDelayMs > 0)
                    {
                        Thread.Sleep(_options.ReconnectDelayMs);
                    }

                    OpenPort();
                    IsConnected = true;
                    InvokeConnect();
                }
                catch (Exception ex)
                {
                    IsConnected = false;
                    Logging.Logger?.LogError(ex, "[{Function}]:[{PrinterName}] Serial reconnect failed for {PortName}.", $"{this}.{MethodBase.GetCurrentMethod().Name}", PrinterName, _options.PortName);
                }
            }
        }

        protected override void OverridableDispose()
        {
            DisposePort();
        }
    }
}
