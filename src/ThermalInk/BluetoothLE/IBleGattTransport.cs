using System;
using System.Threading;
using System.Threading.Tasks;

namespace ThermalInk.BluetoothLE
{
    /// <summary>
    /// Low-level BLE GATT transport used by <see cref="BlePrinter"/>. Implementations connect to a device,
    /// resolve a writable + notifiable characteristic pair, chunk writes, and forward notifications as byte arrays.
    /// Implement this interface to support other platforms or for tests.
    /// </summary>
    public interface IBleGattTransport : IDisposable
    {
        string DeviceId { get; }

        string DeviceName { get; }

        Task ConnectAsync(BlePrinterOptions options, CancellationToken cancellationToken);

        /// <summary>Writes ESC/POS bytes to the write characteristic (implementations split into MTU-safe chunks).</summary>
        Task WriteAsync(byte[] data, CancellationToken cancellationToken);

        /// <summary>Raised for each notification/indication received from the printer.</summary>
        event EventHandler<byte[]> NotificationReceived;
    }
}
