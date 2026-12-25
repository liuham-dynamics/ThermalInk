using System;

namespace ThermalInk.BluetoothLE
{
    /// <summary>Options for <see cref="BlePrinter"/>.</summary>
    public sealed class BlePrinterOptions
    {
        /// <summary>Device ID returned by <see cref="BluetoothLEPrinterDiscovery.FindDevicesAsync"/> (recommended; persist this).</summary>
        public string DeviceId { get; set; }

        /// <summary>Display name used to locate a device when <see cref="DeviceId"/> is not supplied (e.g. "MTP-II_0EFC").</summary>
        public string DeviceName { get; set; }

        /// <summary>When true (default), probe known printer GATT profiles: FF00/FF02/FF01, Microchip Transparent UART 49535343-..., and 18F0/2AF1/2AF0.</summary>
        public bool AutoProbeServices { get; set; } = true;

        /// <summary>Explicit service UUID when <see cref="AutoProbeServices"/> is false.</summary>
        public string ServiceUuid { get; set; }

        /// <summary>Explicit write characteristic UUID when <see cref="AutoProbeServices"/> is false.</summary>
        public string WriteCharacteristicUuid { get; set; }

        /// <summary>Explicit notify/indicate characteristic UUID when <see cref="AutoProbeServices"/> is false.</summary>
        public string NotifyCharacteristicUuid { get; set; }

        /// <summary>Maximum GATT payload bytes per write chunk (BLE default ATT payload is 20 bytes). Default 20.</summary>
        public int MaxWriteChunkSize { get; set; } = 20;

        public int ConnectTimeoutMs { get; set; } = 15000;

        public int WriteTimeoutMs { get; set; } = 5000;

        public string PrinterName { get; set; }

        internal void Validate()
        {
            if (MaxWriteChunkSize < 20 || MaxWriteChunkSize > 512)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxWriteChunkSize), "MaxWriteChunkSize must be between 20 and 512.");
            }

            if (ConnectTimeoutMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ConnectTimeoutMs), "ConnectTimeoutMs must be positive.");
            }

            if (WriteTimeoutMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(WriteTimeoutMs), "WriteTimeoutMs must be positive.");
            }

            if (!AutoProbeServices && (string.IsNullOrWhiteSpace(ServiceUuid) || string.IsNullOrWhiteSpace(WriteCharacteristicUuid) || string.IsNullOrWhiteSpace(NotifyCharacteristicUuid)))
            {
                throw new ArgumentException("When AutoProbeServices is false, ServiceUuid, WriteCharacteristicUuid and NotifyCharacteristicUuid are required.", nameof(AutoProbeServices));
            }
        }
    }
}
