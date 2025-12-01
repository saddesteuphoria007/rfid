using System;
using System.Threading;
using System.Threading.Tasks;

namespace RfidBluetoothDemo
{
    // Minimal interface-style helper that raises TagRead events and StatusChanged events.
    public class ZebraRfidHelper
    {
        private CancellationTokenSource? _cts;

        // Event when a tag is read (string e.g. EPC)
        public event EventHandler<string>? TagRead;

        // Event for status/log messages
        public event EventHandler<string>? StatusChanged;

        // Call to initialize reader (in real implementation make SDK calls here)
        public async Task InitializeAsync()
        {
            // Simulate initialization delay
            StatusChanged?.Invoke(this, "Initializing RFID reader...");
            await Task.Delay(500);
            StatusChanged?.Invoke(this, "RFID reader initialized.");
        }

        // Start a continuous simulated read
        public void StartReading()
        {
            if (_cts != null) return; // already reading
            _cts = new CancellationTokenSource();
            _ = Task.Run(() => SimulateReadsAsync(_cts.Token));
            StatusChanged?.Invoke(this, "Started reading tags.");
        }

        public void StopReading()
        {
            if (_cts == null) return;
            _cts.Cancel();
            _cts = null;
            StatusChanged?.Invoke(this, "Stopped reading tags.");
        }

        internal async Task ApplyInventorySettingsAsync(InventorySettings settings)
        {
            throw new NotImplementedException();
        }

        internal async Task _awaitSetTransmitPowerAsync(int v)
        {
            throw new NotImplementedException();
        }

        private async Task SimulateReadsAsync(CancellationToken ct)
        {
            int counter = 1;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    // simulate discovering a tag every 700ms
                    await Task.Delay(700, ct);
                    var tag = $"EPC-{DateTime.UtcNow:HHmmss}-{counter++:D3}";
                    TagRead?.Invoke(this, tag);
                    // occasionally emit status
                    if (counter % 10 == 0)
                        StatusChanged?.Invoke(this, $"Simulated {counter} tags read.");
                }
            }
            catch (OperationCanceledException) { }
        }
    }
}
