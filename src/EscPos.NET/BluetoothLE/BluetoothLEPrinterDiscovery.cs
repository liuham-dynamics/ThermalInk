using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace EscPos.NET.BluetoothLE
{
    /// <summary>Discovers Bluetooth Low Energy devices so the user can pick one and persist its BleDeviceInfo.Id.</summary>
    public static class BluetoothLEPrinterDiscovery
    {
        public static async Task<IReadOnlyList<BleDeviceInfo>> FindDevicesAsync(CancellationToken cancellationToken = default)
        {
#if WINDOWS
            return await WindowsBleGattTransport.FindDevicesAsync(cancellationToken).ConfigureAwait(false);
#else
            await Task.CompletedTask.ConfigureAwait(false);
            throw new PlatformNotSupportedException(
                "BLE discovery is only available on Windows targets (net10.0-windows10.0.19041.0 or net11.0-windows10.0.19041.0).");
#endif
        }
    }
}
