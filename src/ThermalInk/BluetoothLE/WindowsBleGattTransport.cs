#if WINDOWS
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace ThermalInk.BluetoothLE
{
    /// <summary>
    /// Windows BLE GATT transport (WinRT). Probes known printer profiles in order:
    ///   1. Vendor serial FF00 / write FF02 / notify FF01 (common on low-cost ESC/POS BLE printers)
    ///   2. Microchip Transparent UART 49535343-fe7d-4ae5-8fa9-9fafd205e455 (write ...8841..., notify ...1e4d...)
    ///   3. ZPrinter-style 18F0 / write 2AF1 / notify 2AF0
    /// Requires an application targeting net10.0-windows10.0.19041.0 (or net11.0-windows10.0.19041.0).
    /// </summary>
    internal sealed class WindowsBleGattTransport : IBleGattTransport
    {
        private static readonly (Guid Service, Guid Write, Guid Notify)[] KnownProfiles =
        {
            (Guid.Parse("0000ff00-0000-1000-8000-00805f9b34fb"), Guid.Parse("0000ff02-0000-1000-8000-00805f9b34fb"), Guid.Parse("0000ff01-0000-1000-8000-00805f9b34fb")),
            (Guid.Parse("49535343-fe7d-4ae5-8fa9-9fafd205e455"), Guid.Parse("49535343-8841-43f4-a8d4-ecbe34729bb3"), Guid.Parse("49535343-1e4d-4bd9-ba61-23c647249616")),
            (Guid.Parse("000018f0-0000-1000-8000-00805f9b34fb"), Guid.Parse("00002af1-0000-1000-8000-00805f9b34fb"), Guid.Parse("00002af0-0000-1000-8000-00805f9b34fb")),
        };

        private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
        private BluetoothLEDevice _device;
        private GattDeviceService _service;
        private GattCharacteristic _writeCharacteristic;
        private GattCharacteristic _notifyCharacteristic;
        private int _chunkSize = 20;
        private int _writeTimeoutMs = 5000;

        public string DeviceId { get; private set; }

        public string DeviceName { get; private set; }

        public event EventHandler<byte[]> NotificationReceived;

        public async Task ConnectAsync(BlePrinterOptions options, CancellationToken cancellationToken)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(options.ConnectTimeoutMs);
            var connectionToken = timeoutCts.Token;
            try
            {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            connectionToken.ThrowIfCancellationRequested();

            string deviceId = options.DeviceId;
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                var devices = await FindDevicesAsync(connectionToken).ConfigureAwait(false);
                BleDeviceInfo match = null;
                foreach (var device in devices)
                {
                    if (string.Equals(device.Name, options.DeviceName, StringComparison.OrdinalIgnoreCase))
                    {
                        match = device;
                        break;
                    }
                }

                if (match == null)
                {
                    throw new IOException(
                        $"No BLE device named '{options.DeviceName}' was found. Pair the printer in Windows Settings and pass DeviceId " +
                        "obtained from BluetoothLEPrinterDiscovery.FindDevicesAsync (save it for future connections).");
                }

                deviceId = match.Id;
            }

            _device = await BluetoothLEDevice.FromIdAsync(deviceId).AsTask(connectionToken).ConfigureAwait(false);
            if (_device == null)
            {
                throw new IOException($"Windows could not open BLE device '{deviceId}'. Ensure the device is paired and powered on.");
            }

            DeviceId = deviceId;
            DeviceName = string.IsNullOrWhiteSpace(_device.Name) ? options.DeviceName : _device.Name;
            _chunkSize = options.MaxWriteChunkSize;
            _writeTimeoutMs = options.WriteTimeoutMs;

            var profiles = options.AutoProbeServices
                ? KnownProfiles
                : new[]
                {
                    (Service: Guid.Parse(options.ServiceUuid), Write: Guid.Parse(options.WriteCharacteristicUuid), Notify: Guid.Parse(options.NotifyCharacteristicUuid)),
                };

            Exception lastError = null;
            foreach (var profile in profiles)
            {
                connectionToken.ThrowIfCancellationRequested();
                try
                {
                    if (await TryBindAsync(profile.Service, profile.Write, profile.Notify, connectionToken).ConfigureAwait(false))
                    {
                        return;
                    }
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    lastError = ex;
                    DisposeBinding();
                }
            }

            throw new IOException(
                $"Unable to bind a writable + notifiable BLE GATT profile on '{DeviceName ?? DeviceId}' (tried {profiles.Length} profile(s)). " +
                "The device may be off/unreachable, or it uses different UUIDs; pass explicit UUIDs with AutoProbeServices = false.",
                lastError);
                    }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                DisposeBinding();
                try { _device?.Dispose(); } catch { }
                _device = null;
                throw new TimeoutException($"Connecting to BLE printer '{options.DeviceName ?? options.DeviceId}' did not complete within {options.ConnectTimeoutMs} ms. The device may be powered off, out of range, or not paired; wake/pair it and retry.");
            }
        }

        private async Task<bool> TryBindAsync(Guid serviceUuid, Guid writeUuid, Guid notifyUuid, CancellationToken cancellationToken)
        {
            var servicesResult = await _device.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken).ConfigureAwait(false);
            if (servicesResult.Status != GattCommunicationStatus.Success)
            {
                return false;
            }

            foreach (var service in servicesResult.Services)
            {
                if (service.Uuid != serviceUuid)
                {
                    continue;
                }

                var characteristicsResult = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken).ConfigureAwait(false);
                if (characteristicsResult.Status != GattCommunicationStatus.Success)
                {
                    service.Dispose();
                    continue;
                }

                GattCharacteristic write = null;
                GattCharacteristic notify = null;
                foreach (var characteristic in characteristicsResult.Characteristics)
                {
                    var properties = characteristic.CharacteristicProperties;
                    if (characteristic.Uuid == writeUuid &&
                        (properties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse) || properties.HasFlag(GattCharacteristicProperties.Write)))
                    {
                        write = characteristic;
                    }

                    if (characteristic.Uuid == notifyUuid &&
                        (properties.HasFlag(GattCharacteristicProperties.Notify) || properties.HasFlag(GattCharacteristicProperties.Indicate)))
                    {
                        notify = characteristic;
                    }
                }

                if (write == null || notify == null)
                {
                    service.Dispose();
                    continue;
                }

                var cccdValue = notify.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)
                    ? GattClientCharacteristicConfigurationDescriptorValue.Notify
                    : GattClientCharacteristicConfigurationDescriptorValue.Indicate;

                var cccdStatus = await notify.WriteClientCharacteristicConfigurationDescriptorAsync(cccdValue).AsTask(cancellationToken).ConfigureAwait(false);
                if (cccdStatus != GattCommunicationStatus.Success)
                {
                    service.Dispose();
                    continue;
                }

                _service = service;
                _writeCharacteristic = write;
                _notifyCharacteristic = notify;
                _notifyCharacteristic.ValueChanged += OnValueChanged;
                return true;
            }

            return false;
        }

        private void OnValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
        {
            try
            {
                var reader = DataReader.FromBuffer(args.CharacteristicValue);
                var data = new byte[reader.UnconsumedBufferLength];
                reader.ReadBytes(data);
                NotificationReceived?.Invoke(this, data);
            }
            catch (Exception)
            {
                // Ignore malformed notifications.
            }
        }

        public async Task WriteAsync(byte[] data, CancellationToken cancellationToken)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var writeCharacteristic = _writeCharacteristic ?? throw new InvalidOperationException("BLE transport is not connected.");
            await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_writeTimeoutMs);

                var writeOption = writeCharacteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse)
                    ? GattWriteOption.WriteWithoutResponse
                    : GattWriteOption.WriteWithResponse;

                for (var offset = 0; offset < data.Length; offset += _chunkSize)
                {
                    var length = Math.Min(_chunkSize, data.Length - offset);
                    var chunk = new byte[length];
                    System.Buffer.BlockCopy(data, offset, chunk, 0, length);

                    using var writer = new DataWriter();
                    writer.WriteBytes(chunk);
                    var buffer = writer.DetachBuffer();

                    GattWriteResult result;
                    try
                    {
                        result = await writeCharacteristic.WriteValueWithResultAsync(buffer, writeOption).AsTask(timeoutCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new TimeoutException($"BLE GATT write timed out after {_writeTimeoutMs} ms.");
                    }

                    if (result.Status != GattCommunicationStatus.Success)
                    {
                        throw new IOException($"BLE GATT write failed ({result.Status}).");
                    }
                }
            }
            finally
            {
                _writeLock.Release();
            }
        }

        internal static async Task<IReadOnlyList<BleDeviceInfo>> FindDevicesAsync(CancellationToken cancellationToken)
        {
            var infos = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelector()).AsTask(cancellationToken).ConfigureAwait(false);
            var results = new List<BleDeviceInfo>();
            foreach (var info in infos)
            {
                if (string.IsNullOrWhiteSpace(info.Name))
                {
                    continue;
                }

                var paired = false;
                try
                {
                    paired = info.Pairing != null && info.Pairing.IsPaired;
                }
                catch (Exception)
                {
                }

                results.Add(new BleDeviceInfo(info.Id, info.Name, paired));
            }

            return results;
        }

        private void DisposeBinding()
        {
            if (_notifyCharacteristic != null)
            {
                try { _notifyCharacteristic.ValueChanged -= OnValueChanged; } catch { }
            }

            try { _service?.Dispose(); } catch { }
            _service = null;
            _writeCharacteristic = null;
            _notifyCharacteristic = null;
        }

        public void Dispose()
        {
            DisposeBinding();
            try { _device?.Dispose(); } catch { }
            _device = null;
            _writeLock.Dispose();
        }
    }
}
#endif
