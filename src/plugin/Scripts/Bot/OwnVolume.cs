#if DEBUG
using System;
using System.Runtime.InteropServices;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>
    /// The Windows volume of this program alone. Turned down in the game instead, a recording has a few bits of sound left and crackles.
    /// </summary>
    internal static class OwnVolume
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class Devices
        {
        }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevices
        {
            void EnumAudioEndpoints(int flow, int state, out IntPtr all);

            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevice
        {
            void Activate(ref Guid id, int context, IntPtr options, [MarshalAs(UnmanagedType.IUnknown)] out object made);
        }

        [ComImport, Guid("BFA971F1-4D5E-40BB-935E-967039BFBEE4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessions
        {
            void GetAudioSessionControl(IntPtr session, int flags, out IntPtr control);

            void GetSimpleAudioVolume(IntPtr session, int flags, out IVolume volume);
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IVolume
        {
            void SetMasterVolume(float share, IntPtr context);

            void GetMasterVolume(out float share);
        }

        /// <summary>What Windows says it is afterwards.</summary>
        internal static float Set(float share)
        {
            ((IDevices)new Devices()).GetDefaultAudioEndpoint(0, 0, out var device);
            var id = typeof(ISessions).GUID;
            device.Activate(ref id, 23, IntPtr.Zero, out var sessions);
            ((ISessions)sessions).GetSimpleAudioVolume(IntPtr.Zero, 0, out var volume);
            volume.SetMasterVolume(share, IntPtr.Zero);
            volume.GetMasterVolume(out var now);
            return now;
        }
    }
}
#endif
