using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace FalconBMSArduinoConnector.VJoy
{
    /// <summary>Reply to an Inputs frame. Same values as FbacInputStatus in FBAC_Commands.h.</summary>
    internal enum InputStatus : byte
    {
        Off = 0,        // no vJoy device selected for the tab
        Ok = 1,
        NoVJoy = 2,     // not installed or not enabled
        NoDevice = 3,   // the device does not exist, or another program has it
        Damaged = 0xFF, // the board sends the frame again
    }

    /// <summary>
    /// Turns the button and axis states that boards send into vJoy devices.
    ///
    /// A board always sends its complete state. That is kept per tab and per source (the board on
    /// USB, or one of its I2C slaves), and the buttons of everything on one vJoy device are
    /// combined. Only differences are written to vJoy.
    ///
    /// Buttons of a source that goes quiet are released, so a dead board cannot hold one down.
    /// Axes stay where they were, so a throttle does not jump.
    ///
    /// Called from the serial threads, the UI thread and a timer; one lock covers everything.
    /// </summary>
    internal sealed class VJoyManager
    {
        public const int MaxDevices = 16;
        public const int MaxPayload = 3 + ButtonBytes + 2 * AxisCount;
        private const int ButtonBytes = 16;
        private const int AxisCount = 8;
        private const long SourceTimeoutMs = 3000; // boards repeat their state every 500 ms
        private const long RetryMs = 2000;

        private static readonly Lazy<VJoyManager> shared = new Lazy<VJoyManager>(() =>
        {
            var clock = Stopwatch.StartNew();
            var manager = new VJoyManager(new VJoyNative(), () => clock.ElapsedMilliseconds);
            // Not the UI timer: that one stands still while a connection is being opened
            manager.timer = new Timer(_ => manager.ReleaseQuietSources(), null, 250, 250);
            return manager;
        });
        public static VJoyManager Shared => shared.Value;

        private sealed class Source
        {
            public byte[] Buttons = new byte[ButtonBytes];
            public int?[] Axes = new int?[AxisCount];
            public long LastSeen;
        }
        private sealed class Tab
        {
            public int Device;
            public readonly Dictionary<byte, Source> Sources = new Dictionary<byte, Source>();
        }
        private sealed class Device
        {
            public int Id;
            public InputStatus Status = InputStatus.NoDevice;
            public long? NextCheck;
            public int ButtonCount;
            public int?[] Axes = new int?[AxisCount];
            // What vJoy was last told. Null right after acquiring, when its state is unknown.
            public byte[] WrittenButtons;
            public int?[] WrittenAxes = new int?[AxisCount];
        }

        private readonly object gate = new object();
        private readonly IVJoyDriver driver;
        private readonly Func<long> now;
        private readonly Dictionary<object, Tab> tabs = new Dictionary<object, Tab>();
        private readonly Dictionary<int, Device> devices = new Dictionary<int, Device>();
        private Timer timer;

        public VJoyManager(IVJoyDriver driver, Func<long> now)
        {
            this.driver = driver;
            this.now = now;
        }

        /// <summary>Selects the vJoy device (1-16, or 0 for none) that a tab's boards feed.</summary>
        public void SetDevice(object tabKey, int id)
        {
            if (id < 0 || id > MaxDevices) id = 0;
            lock (gate)
            {
                if (!tabs.TryGetValue(tabKey, out Tab tab))
                {
                    if (id == 0) return;
                    tabs[tabKey] = tab = new Tab();
                }
                if (tab.Device == id) return;

                int old = tab.Device;
                tab.Device = id;
                if (id == 0) tabs.Remove(tabKey);
                LeaveDevice(old);

                if (id == 0 || tab.Sources.Count == 0) return;
                Device device = GetDevice(id);
                foreach (Source source in tab.Sources.Values)
                    for (int i = 0; i < AxisCount; i++)
                        device.Axes[i] = source.Axes[i] ?? device.Axes[i];
                Write(device);
            }
        }

        /// <summary>
        /// Takes [source][buttonBytes][axisMask][buttons...][u16 per axis] and returns the status
        /// to send back to the board.
        /// </summary>
        public InputStatus Submit(object tabKey, byte[] payload)
        {
            if (payload == null || payload.Length < 3 || payload[1] > ButtonBytes) return InputStatus.Damaged;
            int buttonBytes = payload[1], axisMask = payload[2];
            int axes = Enumerable.Range(0, AxisCount).Count(i => (axisMask >> i & 1) != 0);
            if (payload.Length != 3 + buttonBytes + 2 * axes) return InputStatus.Damaged;

            lock (gate)
            {
                if (!tabs.TryGetValue(tabKey, out Tab tab)) return InputStatus.Off;
                if (!tab.Sources.TryGetValue(payload[0], out Source source))
                    tab.Sources[payload[0]] = source = new Source();
                source.LastSeen = now();

                Array.Clear(source.Buttons, 0, ButtonBytes);
                Array.Copy(payload, 3, source.Buttons, 0, buttonBytes);

                Device device = GetDevice(tab.Device);
                int at = 3 + buttonBytes;
                for (int i = 0; i < AxisCount; i++)
                {
                    if ((axisMask >> i & 1) == 0) continue;
                    int position = Math.Min(payload[at] | payload[at + 1] << 8, 32767);
                    at += 2;
                    // Only a movement counts, so two boards with the same axis do not fight over it
                    if (source.Axes[i] == position) continue;
                    source.Axes[i] = position;
                    device.Axes[i] = position;
                }
                Write(device);
                return device.Status;
            }
        }

        /// <summary>The tab's board is disconnected: let go of all its buttons.</summary>
        public void Release(object tabKey)
        {
            lock (gate)
            {
                if (!tabs.TryGetValue(tabKey, out Tab tab) || tab.Sources.Count == 0) return;
                tab.Sources.Clear();
                Write(GetDevice(tab.Device));
            }
        }

        public void ReleaseQuietSources()
        {
            lock (gate)
            {
                foreach (Tab tab in tabs.Values)
                {
                    var quiet = tab.Sources.Where(s => now() - s.Value.LastSeen > SourceTimeoutMs).Select(s => s.Key).ToList();
                    if (quiet.Count == 0) continue;
                    foreach (byte key in quiet) tab.Sources.Remove(key);
                    Write(GetDevice(tab.Device));
                }
            }
        }

        /// <summary>One line for the tab page.</summary>
        public string Describe(object tabKey)
        {
            lock (gate)
            {
                if (!tabs.TryGetValue(tabKey, out Tab tab)) return "";
                Device device = GetDevice(tab.Device);
                CheckDevice(device);
                switch (device.Status)
                {
                    case InputStatus.NoVJoy:
                        return "vJoy is not installed, or it is disabled.";
                    case InputStatus.NoDevice:
                        return $"vJoy device {device.Id} is missing or used by another program. Check Configure vJoy.";
                }
                if (tab.Sources.Count == 0) return $"vJoy device {device.Id} is ready. No inputs from this board yet.";

                var pressed = PressedButtons(tab.Sources.Values);
                int highest = pressed.LastOrDefault();
                if (highest > device.ButtonCount)
                    return $"Button {highest} is pressed, but vJoy device {device.Id} has only {device.ButtonCount}. Add more in Configure vJoy.";
                return $"vJoy device {device.Id}, pressed: " + (pressed.Count == 0 ? "none" : string.Join(", ", pressed));
            }
        }

        private static List<int> PressedButtons(IEnumerable<Source> sources)
        {
            byte[] all = Combine(sources);
            return Enumerable.Range(1, ButtonBytes * 8).Where(b => IsPressed(all, b)).ToList();
        }

        private static byte[] Combine(IEnumerable<Source> sources)
        {
            var all = new byte[ButtonBytes];
            foreach (Source source in sources)
                for (int i = 0; i < ButtonBytes; i++)
                    all[i] |= source.Buttons[i];
            return all;
        }

        private static bool IsPressed(byte[] buttons, int button) =>
            (buttons[(button - 1) / 8] >> (button - 1) % 8 & 1) != 0;

        private Device GetDevice(int id)
        {
            if (!devices.TryGetValue(id, out Device device))
                devices[id] = device = new Device { Id = id };
            return device;
        }

        private void LeaveDevice(int id)
        {
            if (!devices.TryGetValue(id, out Device device)) return;
            Write(device); // lets go of the buttons of the tab that left
            if (tabs.Values.Any(t => t.Device == id)) return;
            if (device.Status == InputStatus.Ok) driver.Relinquish(id);
            devices.Remove(id);
        }

        /// <summary>
        /// Acquires the device, or checks that it is still ours (it is lost when the user
        /// reconfigures vJoy). Every 2 s at most, because vJoy may be installed or freed later.
        /// </summary>
        private void CheckDevice(Device device)
        {
            if (device.NextCheck.HasValue && now() < device.NextCheck.Value) return;
            device.NextCheck = now() + RetryMs;

            if (!driver.IsAvailable) { device.Status = InputStatus.NoVJoy; return; }
            if (device.Status == InputStatus.Ok && driver.IsOwned(device.Id)) return;
            if (!driver.Acquire(device.Id)) { device.Status = InputStatus.NoDevice; return; }

            device.Status = InputStatus.Ok;
            device.ButtonCount = Math.Min(driver.ButtonCount(device.Id), ButtonBytes * 8);
            device.WrittenButtons = null;
            device.WrittenAxes = new int?[AxisCount];
        }

        private void Write(Device device)
        {
            CheckDevice(device);
            if (device.Status != InputStatus.Ok) return;

            byte[] buttons = Combine(tabs.Values.Where(t => t.Device == device.Id).SelectMany(t => t.Sources.Values));
            bool ok = true;
            for (int b = 1; b <= device.ButtonCount; b++)
            {
                bool pressed = IsPressed(buttons, b);
                if (device.WrittenButtons == null || IsPressed(device.WrittenButtons, b) != pressed)
                    ok &= driver.SetButton(device.Id, b, pressed);
            }
            device.WrittenButtons = buttons;

            for (int i = 0; i < AxisCount; i++)
            {
                if (!device.Axes[i].HasValue || device.Axes[i] == device.WrittenAxes[i]) continue;
                ok &= driver.SetAxis(device.Id, i, device.Axes[i].Value);
                device.WrittenAxes[i] = device.Axes[i];
            }

            if (ok) return;
            Debug.WriteLine($"Lost vJoy device {device.Id}");
            driver.Relinquish(device.Id); // acquired again, and written in full, at the next check
            device.Status = InputStatus.NoDevice;
        }
    }
}
