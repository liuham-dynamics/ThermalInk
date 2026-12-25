using System;

namespace ThermalInk.BluetoothLE
{
    internal static class BleTransportFactory
    {
        public static IBleGattTransport Create()
        {
#if WINDOWS
            return new WindowsBleGattTransport();
#else
            throw new PlatformNotSupportedException(
                "The built-in BLE GATT transport is only available on Windows targets (net10.0-windows10.0.19041.0 or net11.0-windows10.0.19041.0). " +
                "Target a Windows TFM in your application, or implement ThermalInk.BluetoothLE.IBleGattTransport for your platform and pass it to BlePrinter.ConnectAsync(options, transport).");
#endif
        }
    }
}
