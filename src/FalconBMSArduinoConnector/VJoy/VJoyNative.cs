using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace FalconBMSArduinoConnector.VJoy
{
    /// <summary>What VJoyManager needs from vJoy. An interface so it can be tested without the driver.</summary>
    internal interface IVJoyDriver
    {
        /// <summary>vJoy is installed and enabled. Never throws; may become true later.</summary>
        bool IsAvailable { get; }
        bool IsOwned(int device);
        bool Acquire(int device);
        void Relinquish(int device);
        int ButtonCount(int device);
        bool SetButton(int device, int button, bool pressed);
        /// <param name="axis">0-7: X, Y, Z, RX, RY, RZ, slider 1, slider 2</param>
        /// <param name="position">0-32767. Ignored if the device has no such axis.</param>
        bool SetAxis(int device, int axis, int position);
    }

    /// <summary>
    /// Calls vJoyInterface.dll from the user's own vJoy installation. Its version has to match the
    /// driver, so FBAC does not ship one. The DLL is loaded by full path at run time, because most
    /// users do not have vJoy and FBAC must work without it.
    /// </summary>
    internal sealed class VJoyNative : IVJoyDriver
    {
        private const string DllName = "vJoyInterface.dll";
        private const uint FirstAxisUsage = 0x30; // HID_USAGE_X; the other seven follow it
        private const int StatusOwned = 0, StatusFree = 1; // enum VjdStat

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NoArgs();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DeviceArg(uint device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DeviceVoid(uint device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetBtnFn(int value, uint device, byte button);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetAxisFn(int value, uint device, uint axis);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int AxisLimitFn(uint device, uint axis, out int limit);

        private NoArgs vJoyEnabled;
        private DeviceArg getStatus, acquire, buttonNumber;
        private DeviceVoid relinquish;
        private SetBtnFn setBtn;
        private SetAxisFn setAxis;
        private AxisLimitFn axisMin, axisMax;
        private bool loaded;
        // [device, axis] -> {min, max}, or an empty array when the device lacks the axis
        private readonly int[,][] axisRange = new int[17, 8][];

        public bool IsAvailable => (loaded || (loaded = Load())) && vJoyEnabled() != 0;

        public bool IsOwned(int device) => getStatus((uint)device) == StatusOwned;

        public bool Acquire(int device)
        {
            int status = getStatus((uint)device);
            if (status == StatusFree && acquire((uint)device) == 0) return false;
            if (status != StatusFree && status != StatusOwned) return false;

            for (int axis = 0; axis < 8; axis++)
                axisRange[device, axis] =
                    axisMin((uint)device, FirstAxisUsage + (uint)axis, out int min) != 0 &&
                    axisMax((uint)device, FirstAxisUsage + (uint)axis, out int max) != 0
                        ? new[] { min, max }
                        : new int[0];
            return true;
        }

        public void Relinquish(int device) => relinquish((uint)device);

        public int ButtonCount(int device) => Math.Max(0, buttonNumber((uint)device));

        public bool SetButton(int device, int button, bool pressed) =>
            setBtn(pressed ? 1 : 0, (uint)device, (byte)button) != 0;

        public bool SetAxis(int device, int axis, int position)
        {
            int[] range = axisRange[device, axis];
            if (range == null || range.Length == 0) return true;
            long value = range[0] + (long)position * (range[1] - range[0]) / 32767;
            return setAxis((int)value, (uint)device, FirstAxisUsage + (uint)axis) != 0;
        }

        private bool Load()
        {
            try
            {
                string path = FindDll();
                if (path == null) return false;
                IntPtr module = LoadLibrary(path);
                if (module == IntPtr.Zero)
                {
                    Debug.WriteLine($"Could not load {path}: error {Marshal.GetLastWin32Error()}");
                    return false;
                }
                vJoyEnabled = Bind<NoArgs>(module, "vJoyEnabled");
                getStatus = Bind<DeviceArg>(module, "GetVJDStatus");
                acquire = Bind<DeviceArg>(module, "AcquireVJD");
                relinquish = Bind<DeviceVoid>(module, "RelinquishVJD");
                buttonNumber = Bind<DeviceArg>(module, "GetVJDButtonNumber");
                setBtn = Bind<SetBtnFn>(module, "SetBtn");
                setAxis = Bind<SetAxisFn>(module, "SetAxis");
                axisMin = Bind<AxisLimitFn>(module, "GetVJDAxisMin");
                axisMax = Bind<AxisLimitFn>(module, "GetVJDAxisMax");
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("vJoy is not usable: " + ex.Message);
                return false;
            }
        }

        private static T Bind<T>(IntPtr module, string name) where T : class
        {
            IntPtr address = GetProcAddress(module, name);
            if (address == IntPtr.Zero) throw new EntryPointNotFoundException(name);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        private static string FindDll()
        {
            bool x64 = Environment.Is64BitProcess;

            // vJoy's installer notes the folders in its uninstall entry. The name of that entry is
            // chosen at install time, so look for the value rather than for the name.
            var view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32;
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var uninstall = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
            {
                foreach (string name in uninstall?.GetSubKeyNames() ?? new string[0])
                    using (var entry = uninstall.OpenSubKey(name))
                    {
                        var folder = entry?.GetValue(x64 ? "DllX64Location" : "DllX86Location") as string;
                        if (string.IsNullOrEmpty(folder)) continue;
                        string path = Path.Combine(folder, DllName);
                        if (File.Exists(path)) return path;
                    }
            }

            // ProgramW6432 is the 64-bit folder even when this process is 32-bit
            string programs = Environment.GetEnvironmentVariable("ProgramW6432")
                ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string fallback = Path.Combine(programs, "vJoy", x64 ? "x64" : "x86", DllName);
            return File.Exists(fallback) ? fallback : null;
        }
    }
}
