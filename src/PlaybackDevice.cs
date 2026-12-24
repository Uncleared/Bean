using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Bean
{
    // Keep only endpoint IDs and labels in the UI. The worker opens its own
    // WASAPI client, including on retries if a headset is disconnected.
    sealed class PlaybackDevice
    {
        public readonly string Id, Name;
        public readonly bool Available;
        readonly string label;

        PlaybackDevice(string id, string name, string label, bool available)
        { Id = id; Name = name; this.label = label; Available = available; }
        public override string ToString() { return label; }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices
        {
            void EnumAudioEndpoints(int flow, uint state, out ICollection collection);
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICollection
        {
            void GetCount(out int count);
            void Item(int index, out IDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void Activate(ref Guid id, int context, IntPtr options, [MarshalAs(UnmanagedType.IUnknown)] out object client);
            void OpenPropertyStore(int access, out IProperties properties);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            void GetState(out int state);
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProperties
        {
            void GetCount(); void GetAt();
            void GetValue(ref PropertyKey key, out Variant value);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey { public Guid Format; public uint Index; }
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct Variant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public IntPtr Text; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);

        static string FriendlyName(IDevice device)
        {
            IProperties properties;
            device.OpenPropertyStore(0, out properties);
            try
            {
                var key = new PropertyKey { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Index = 14 };
                Variant value;
                properties.GetValue(ref key, out value);
                try
                {
                    string text = value.Type == 31 ? Marshal.PtrToStringUni(value.Text) : null;
                    return String.IsNullOrWhiteSpace(text) ? "Playback device" : text.Replace('\r', ' ').Replace('\n', ' ');
                }
                finally { PropVariantClear(ref value); }
            }
            finally { Marshal.ReleaseComObject(properties); }
        }

        public static List<PlaybackDevice> Options(string savedId, string savedName)
        {
            var outputs = new List<PlaybackDevice>();
            IDevices devices = null;
            ICollection collection = null;
            IDevice current = null;
            string defaultName = null;
            try
            {
                devices = (IDevices)new Devices();
                try
                {
                    devices.GetDefaultAudioEndpoint(0, 0, out current);
                    defaultName = FriendlyName(current);
                }
                catch (COMException) { } // A machine can have no current default.
                devices.EnumAudioEndpoints(0, 1, out collection); // Active render endpoints only.
                int count;
                collection.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IDevice device = null;
                    try
                    {
                        collection.Item(i, out device);
                        string id;
                        device.GetId(out id);
                        string name = FriendlyName(device);
                        outputs.Add(new PlaybackDevice(id, name, name, true));
                    }
                    catch (COMException) { } // An endpoint can disappear during enumeration.
                    finally { if (device != null) Marshal.ReleaseComObject(device); }
                }
            }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            finally
            {
                if (current != null) Marshal.ReleaseComObject(current);
                if (collection != null) Marshal.ReleaseComObject(collection);
                if (devices != null) Marshal.ReleaseComObject(devices);
            }
            outputs.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
            outputs.Insert(0, new PlaybackDevice("", "", "Windows default · " + (defaultName ?? "Unavailable"), defaultName != null));
            if (!String.IsNullOrEmpty(savedId) && !outputs.Exists(o => o.Id == savedId))
                outputs.Add(new PlaybackDevice(savedId, savedName, "Unavailable · " + savedName, false));
            return outputs;
        }

        public static object Activate(string deviceId, Guid service)
        {
            var devices = (IDevices)new Devices();
            IDevice device = null;
            try
            {
                if (String.IsNullOrEmpty(deviceId)) devices.GetDefaultAudioEndpoint(0, 0, out device);
                else devices.GetDevice(deviceId, out device);
                int state;
                device.GetState(out state);
                if (state != 1) throw new COMException("The selected playback device is unavailable.");
                object client;
                device.Activate(ref service, 23, IntPtr.Zero, out client);
                return client;
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(devices);
            }
        }
    }
}
