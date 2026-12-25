namespace ThermalInk.BluetoothLE
{
    /// <summary>A Bluetooth Low Energy device exposed by discovery.</summary>
    public sealed class BleDeviceInfo
    {
        public BleDeviceInfo(string id, string name, bool isPaired)
        {
            Id = id;
            Name = name;
            IsPaired = isPaired;
        }

        /// <summary>Stable device identifier to persist and pass as <see cref="BlePrinterOptions.DeviceId"/>.</summary>
        public string Id { get; }

        public string Name { get; }

        public bool IsPaired { get; }
    }
}
