using System;
using System.IO.Ports;

namespace ThermalInk
{
    /// <summary>
    /// Settings for <see cref="SerialPrinter"/>. Defaults preserve the historical SerialPort defaults
    /// (115200 8-N-1, no handshake, DTR/RTS off) while adding finite timeouts and opt-in reconnect.
    /// </summary>
    public sealed class SerialPrinterOptions
    {
        public string PortName { get; set; }
        public int BaudRate { get; set; } = 115200;
        public int DataBits { get; set; } = 8;
        public Parity Parity { get; set; } = Parity.None;
        public StopBits StopBits { get; set; } = StopBits.One;
        public Handshake Handshake { get; set; } = Handshake.None;
        public bool DtrEnable { get; set; } = false;
        public bool RtsEnable { get; set; } = false;

        /// <summary>Read poll timeout. Must be finite (positive) so the read loop can be cancelled.</summary>
        public int ReadTimeoutMs { get; set; } = 250;

        /// <summary>Write timeout for SerialPort writes.</summary>
        public int WriteTimeoutMs { get; set; } = 3000;

        /// <summary>Maximum time to wait for the serial/Bluetooth SPP connection to open.</summary>
        public int OpenTimeoutMs { get; set; } = 15000;

        /// <summary>Opt-in (default off): attempt to reopen the port when a write fails with an I/O error.</summary>
        public bool ReconnectOnFailure { get; set; } = false;

        public int ReconnectDelayMs { get; set; } = 500;

        public string PrinterName { get; set; }

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(PortName))
            {
                throw new ArgumentException("PortName must be specified (for example 'COM7'). Bluetooth COM ports are reassigned when devices are re-paired.", nameof(PortName));
            }

            if (BaudRate <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(BaudRate), "BaudRate must be positive.");
            }

            if (DataBits < 5 || DataBits > 8)
            {
                throw new ArgumentOutOfRangeException(nameof(DataBits), "DataBits must be between 5 and 8.");
            }

            if (!Enum.IsDefined(typeof(Parity), Parity))
            {
                throw new ArgumentOutOfRangeException(nameof(Parity));
            }

            if (!Enum.IsDefined(typeof(StopBits), StopBits))
            {
                throw new ArgumentOutOfRangeException(nameof(StopBits));
            }

            if (!Enum.IsDefined(typeof(Handshake), Handshake))
            {
                throw new ArgumentOutOfRangeException(nameof(Handshake));
            }

            if (ReadTimeoutMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ReadTimeoutMs), "ReadTimeoutMs must be a finite positive value.");
            }

            if (WriteTimeoutMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(WriteTimeoutMs), "WriteTimeoutMs must be a finite positive value.");
            }

            if (OpenTimeoutMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(OpenTimeoutMs), "OpenTimeoutMs must be a finite positive value.");
            }

            if (ReconnectDelayMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ReconnectDelayMs), "ReconnectDelayMs must not be negative.");
            }
        }
    }
}
