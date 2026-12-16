using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace Luma
{
    internal sealed class Strip
    {
        public string Name;
        public ulong Address;
        public BluetoothAddressType Kind;
        public short Signal;
        public override string ToString()
        {
            return Name + "   ·   " + (Address & 0xFFFF).ToString("X4") + "   ·   " + Signal + " dBm";
        }
        public static bool Matches(string name)
        {
            string id = (name ?? "").ToUpperInvariant();
            return id.Contains("BLEDOM") || id.Contains("ELK-BLEDDM") || id.Contains("ELK-BLEDOB");
        }
    }

    internal static class Protocol
    {
        public static byte[] Power(bool on)
        {
            return new byte[] { 0x7e,4,4,(byte)(on ? 0xf0 : 0),0,(byte)(on ? 1 : 0),255,0,0xef };
        }
        public static byte[] Color(byte r, byte g, byte b)
        {
            return new byte[] { 0x7e,7,5,3,r,g,b,0x10,0xef };
        }
        public static byte[] Level(int percent)
        {
            if (percent < 0 || percent > 100) throw new ArgumentOutOfRangeException("percent");
            return new byte[] { 0x7e,4,1,(byte)percent,255,255,255,0,0xef };
        }
    }

    internal sealed class BluetoothLink : IDisposable
    {
        BluetoothLEDevice device;
        GattDeviceService service;
        GattCharacteristic channel;
        GattWriteOption option;
        bool disposed;
        public string Profile { get; private set; }
        public event Action Lost;

        // The inbox .NET compiler sees split WinMD files. Bridge the operation
        // directly, so building this app doesn't require installing the SDK.
        internal static async Task<T> Finish<T>(IAsyncOperation<T> operation)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed = (op, status) => {
                try { done.TrySetResult(op.GetResults()); }
                catch (Exception e) { done.TrySetException(e); }
            };
            if (await Task.WhenAny(done.Task, Task.Delay(11000)) != done.Task)
            {
                try { operation.Cancel(); } catch { }
                throw new TimeoutException(Language.Get("Нет ответа. Отключи Bluetooth на телефоне и повтори поиск."));
            }
            return await done.Task;
        }

        public static async Task<Strip[]> Scan(int milliseconds)
        {
            var adapter = await Finish(BluetoothAdapter.GetDefaultAsync());
            if (adapter == null || !adapter.IsCentralRoleSupported)
                throw new Exception(Language.Get("Windows не нашла адаптер с поддержкой Bluetooth LE."));
            var radio = await Finish(adapter.GetRadioAsync());
            if (radio != null && radio.State == RadioState.Off)
                throw new Exception(Language.Get("Включи Bluetooth в настройках Windows и повтори поиск."));

            var results = new Dictionary<ulong, Strip>();
            var watcher = new BluetoothLEAdvertisementWatcher();
            watcher.ScanningMode = BluetoothLEScanningMode.Active;
            var stopped = new TaskCompletionSource<BluetoothError>(TaskCreationOptions.RunContinuationsAsynchronously);
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> found =
                (sender, ad) => {
                    string name = ad.Advertisement.LocalName;
                    if (!Strip.Matches(name)) return;
                    lock (results) results[ad.BluetoothAddress] = new Strip {
                        Name = name.Trim(), Address = ad.BluetoothAddress,
                        Kind = ad.BluetoothAddressType, Signal = ad.RawSignalStrengthInDBm
                    };
                };
            TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementWatcherStoppedEventArgs> end =
                (sender, e) => stopped.TrySetResult(e.Error);
            watcher.Received += found;
            watcher.Stopped += end;
            try
            {
                watcher.Start();
                if (await Task.WhenAny(stopped.Task, Task.Delay(milliseconds)) == stopped.Task)
                    throw new Exception(Language.Get("Windows остановила поиск Bluetooth LE (") + stopped.Task.Result + ").");
                lock (results) return results.Values.OrderByDescending(x => x.Signal).ToArray();
            }
            finally
            {
                watcher.Received -= found;
                watcher.Stopped -= end;
                watcher.Stop();
            }
        }

        static Guid Id(string code) { return new Guid("0000" + code + "-0000-1000-8000-00805f9b34fb"); }

        public async Task Open(Strip strip)
        {
            device = await Finish(BluetoothLEDevice.FromBluetoothAddressAsync(strip.Address));
            if (device == null && !disposed) device = await Finish(BluetoothLEDevice.FromBluetoothAddressAsync(strip.Address, strip.Kind));
            if (device == null && !disposed)
            {
                var selector = BluetoothLEDevice.GetDeviceSelectorFromBluetoothAddress(strip.Address);
                var infos = await Finish(Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(selector));
                foreach (var info in infos)
                {
                    if (disposed) throw new OperationCanceledException();
                    device = await Finish(BluetoothLEDevice.FromIdAsync(info.Id));
                    if (device != null) break;
                }
            }
            if (disposed) { if (device != null) device.Dispose(); throw new OperationCanceledException(); }
            if (device == null) throw new Exception(Language.Get("Контроллер недоступен. Повтори поиск рядом с лентой."));
            var list = await Finish(device.GetGattServicesAsync(BluetoothCacheMode.Uncached));
            if (list.Status == GattCommunicationStatus.Unreachable)
            {
                await Task.Delay(550);
                if (disposed) throw new OperationCanceledException();
                list = await Finish(device.GetGattServicesAsync(BluetoothCacheMode.Uncached));
            }
            if (list.Status != GattCommunicationStatus.Success)
                throw new Exception(Language.Get("Лента недоступна (") + list.Status + Language.Get("). Отключи Bluetooth на телефоне."));
            try
            {
                foreach (var pair in new[] { new[] {"FFF0", "FFF3"}, new[] {"FFE5", "FFE9"} })
                {
                    foreach (var current in list.Services)
                    {
                        if (disposed) throw new OperationCanceledException();
                        if (current.Uuid != Id(pair[0])) continue;
                        var chars = await Finish(current.GetCharacteristicsAsync(BluetoothCacheMode.Uncached));
                        if (disposed) throw new OperationCanceledException();
                        if (chars.Status != GattCommunicationStatus.Success) continue;
                        foreach (var item in chars.Characteristics)
                        {
                            if (item.Uuid != Id(pair[1])) continue;
                            var flags = item.CharacteristicProperties;
                            if ((flags & GattCharacteristicProperties.WriteWithoutResponse) != 0)
                                option = GattWriteOption.WriteWithoutResponse;
                            else if ((flags & GattCharacteristicProperties.Write) != 0)
                                option = GattWriteOption.WriteWithResponse;
                            else continue;
                            service = current;
                            channel = item;
                            Profile = pair[0] + "/" + pair[1] + " " + option;
                            device.ConnectionStatusChanged += Changed;
                            return;
                        }
                    }
                }
                throw new Exception(Language.Get("Нет подходящего канала BLEDOM. Сервисы: ") +
                    string.Join(", ", list.Services.Select(s => s.Uuid.ToString().Substring(4,4))));
            }
            finally
            {
                foreach (var item in list.Services) if (item != service) item.Dispose();
            }
        }

        void Changed(BluetoothLEDevice sender, object args)
        {
            if (disposed) return;
            try {
                if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
                {
                    var handler = Lost;
                    if (handler != null) handler();
                }
            } catch (ObjectDisposedException) { }
        }

        public async Task Write(byte[] frame)
        {
            if (disposed || channel == null) throw new InvalidOperationException(Language.Get("Нет подключения."));
            using (var writer = new DataWriter())
            {
                writer.WriteBytes(frame);
                var status = await Finish(channel.WriteValueAsync(writer.DetachBuffer(), option));
                if (status != GattCommunicationStatus.Success)
                    throw new Exception(Language.Get("Ошибка отправки (") + status + Language.Get("). Повтори поиск."));
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (device != null) device.ConnectionStatusChanged -= Changed;
            if (service != null) service.Dispose();
            if (device != null) device.Dispose();
        }
    }
}


