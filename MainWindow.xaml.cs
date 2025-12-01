using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace RfidBluetoothDemo
{
    public partial class MainWindow : Window
    {
        private ZebraRfidHelper? _rfidHelper;

        // =================== Bluetooth ===================
        private ObservableCollection<BluetoothDeviceWrapper> _bluetoothDevices = new();
        private BluetoothDeviceWrapper? _selectedDevice;
        private BluetoothLEAdvertisementWatcher? _watcher;

        public MainWindow()
        {
            InitializeComponent();
            InitializeHelpers();
            InitializeBluetooth();
        }

        // =================== RFID Helpers ===================
        private void InitializeHelpers()
        {
            _rfidHelper = new ZebraRfidHelper();

            _rfidHelper.TagRead += async (s, tag) =>
            {
                Dispatcher.Invoke(() =>
                {
                    ListRfidTags?.Items.Add(tag);
                    Log($"Tag read: {tag}");
                });

                if (_selectedDevice != null)
                    await SendTagToBluetoothDevice(tag);
            };

            _rfidHelper.StatusChanged += (s, msg) =>
            {
                Dispatcher.Invoke(() => Log(msg));
            };
        }

        // =================== Bluetooth Helpers ===================
        private void InitializeBluetooth()
        {
            ListBluetoothDevices.ItemsSource = _bluetoothDevices;

            _watcher = new BluetoothLEAdvertisementWatcher
            {
                ScanningMode = BluetoothLEScanningMode.Active
            };

            _watcher.Received += Watcher_Received;
            _watcher.Stopped += (s, e) => Dispatcher.Invoke(() => Log("BLE watcher stopped: " + e.Error));
        }

        private void BtnScanBluetooth_Click(object sender, RoutedEventArgs e)
        {
            _bluetoothDevices.Clear();
            Log("Starting BLE scan...");
            _watcher?.Start();
        }

        private async void Watcher_Received(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
        {
            string id = args.BluetoothAddress.ToString("X");

            if (_bluetoothDevices.Any(d => d.Address == args.BluetoothAddress))
                return;

            string name = args.Advertisement.LocalName;

            if (string.IsNullOrEmpty(name))
            {
                try
                {
                    var btDevice = await BluetoothLEDevice.FromBluetoothAddressAsync(args.BluetoothAddress);
                    if (btDevice != null && !string.IsNullOrEmpty(btDevice.Name))
                        name = btDevice.Name;
                }
                catch
                {
                    // leave as Unknown if failed
                }
            }

            if (string.IsNullOrEmpty(name))
                name = "Unknown";

            var device = new BluetoothDeviceWrapper
            {
                Name = name,
                Id = id,
                Address = args.BluetoothAddress
            };

            Dispatcher.Invoke(() =>
            {
                _bluetoothDevices.Add(device);
                Log($"Found device: {device.Name} ({device.Id})");
            });
        }

        private async void ListBluetoothDevices_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListBluetoothDevices.SelectedItem is BluetoothDeviceWrapper device)
            {
                _selectedDevice = device;
                Log($"Selected device: {_selectedDevice.Name} ({_selectedDevice.Id})");

                try
                {
                    var btDevice = await BluetoothLEDevice.FromBluetoothAddressAsync(_selectedDevice.Address);
                    if (btDevice != null)
                    {
                        var servicesResult = await btDevice.GetGattServicesAsync();
                        Log($"Device has {servicesResult.Services.Count} GATT services.");
                    }
                }
                catch (Exception ex)
                {
                    Log($"Error accessing device services: {ex.Message}");
                }
            }
        }

        private void BtnClearBluetoothLog_Click(object sender, RoutedEventArgs e)
        {
            TxtLog.Clear();
        }

        private async Task SendTagToBluetoothDevice(string tag)
        {
            if (_selectedDevice == null)
            {
                Log("No Bluetooth device selected.");
                return;
            }

            try
            {
                var btDevice = await BluetoothLEDevice.FromBluetoothAddressAsync(_selectedDevice.Address);
                if (btDevice == null)
                {
                    Log("Failed to access selected Bluetooth device.");
                    return;
                }

                var servicesResult = await btDevice.GetGattServicesAsync();
                foreach (var service in servicesResult.Services)
                {
                    var characteristicsResult = await service.GetCharacteristicsAsync();
                    foreach (var ch in characteristicsResult.Characteristics)
                    {
                        if (ch.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write))
                        {
                            var writer = new DataWriter();
                            writer.WriteString(tag);
                            await ch.WriteValueAsync(writer.DetachBuffer());
                            Log($"Sent tag '{tag}' to device.");
                            return;
                        }
                    }
                }

                Log($"No writable characteristic found on {_selectedDevice.Name}.");
            }
            catch (Exception ex)
            {
                Log($"Error sending tag: {ex.Message}");
            }
        }

        // =================== Logging ===================
        private void Log(string message)
        {
            TxtLog?.AppendText($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} - {message}\n");
            TxtLog?.ScrollToEnd();
        }

        // =================== RFID Actions ===================
        private async void BtnScanBt_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Log("Initializing RFID reader...");
                if (_rfidHelper == null)
                {
                    Log("RFID helper is not initialized.");
                    return;
                }

                await _rfidHelper.InitializeAsync();
                _rfidHelper.StartReading();

                BtnScanBt.IsEnabled = false;
                BtnStopBt.IsEnabled = true;
            }
            catch (Exception ex)
            {
                Log("RFID start error: " + ex.Message);
            }
        }

        private void BtnStopBt_Click(object sender, RoutedEventArgs e)
        {
            _rfidHelper?.StopReading();
            BtnScanBt.IsEnabled = true;
            BtnStopBt.IsEnabled = false;
        }

        private async void BtnRefreshBt_Click(object sender, RoutedEventArgs e)
        {
            Log("Refreshing RFID reader...");
            if (_rfidHelper != null)
                await _rfidHelper.InitializeAsync();
        }

        // =================== Zoho Actions ===================
        private async void BtnPullZoho_Click(object sender, RoutedEventArgs e)
        {
            BtnPullZoho.IsEnabled = false;
            try
            {
                Log("Pulling items from Zoho...");
                ListZohoItems?.Items.Clear();

                var jObj = await Task.Run(() => ZohoWrapper.GetItemsAsync());
                var items = new List<(string Name, string SKU)>();
                var itemsToken = jObj?["items"];
                if (itemsToken != null)
                {
                    foreach (var item in itemsToken)
                        items.Add((item["name"]?.ToString() ?? string.Empty, item["sku"]?.ToString() ?? string.Empty));
                }

                foreach (var item in items)
                    ListZohoItems?.Items.Add($"{item.Name} ({item.SKU})");

                Log($"Pulled {items.Count} items from Zoho.");
            }
            catch (Exception ex)
            {
                Log("Error pulling items: " + ex.Message);
            }
            finally
            {
                BtnPullZoho.IsEnabled = true;
            }
        }

        private async void BtnPushZoho_Click(object sender, RoutedEventArgs e)
        {
            BtnPushZoho.IsEnabled = false;
            try
            {
                if (ListRfidTags.Items.Count == 0)
                {
                    MessageBox.Show("No RFID tags detected to push.", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                Log("Pushing RFID tags to Zoho...");
                var tags = new List<string>();
                foreach (var tag in ListRfidTags.Items)
                {
                    if (tag is string t && !string.IsNullOrEmpty(t))
                        tags.Add(t);
                }

                int pushed = 0;
                foreach (var tag in tags)
                {
                    try
                    {
                        await Task.Run(() => ZohoWrapper.CreateItemAsync(tag, tag, 1));
                        pushed++;
                        Log($"Pushed item: {tag}");
                    }
                    catch (Exception ex)
                    {
                        Log($"Error pushing {tag}: {ex.Message}");
                    }
                }

                Log($"Finished pushing tags. Total pushed: {pushed}/{tags.Count}");
            }
            finally
            {
                BtnPushZoho.IsEnabled = true;
            }
        }
    }

    // =================== Helper Class for BLE ===================
    public class BluetoothDeviceWrapper
    {
        public string Name { get; set; } = string.Empty;
        public string Id { get; set; } = string.Empty;
        public ulong Address { get; set; }
        public override string ToString() => Name ?? Id;
    }
}
