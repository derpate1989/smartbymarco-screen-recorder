using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SmartByMarco
{
    sealed class AudioSource
    {
        internal readonly string Id;
        internal readonly string Name;
        internal readonly bool Loopback;

        AudioSource(string id, string name, bool loopback)
        {
            Id = id;
            Name = name;
            Loopback = loopback;
        }

        internal static List<AudioSource> List()
        {
            var devices = new List<AudioSource>();
            var enumerator = CreateEnumerator();
            try
            {
                AddDevices(enumerator, devices, false);
                AddDevices(enumerator, devices, true);
            }
            finally { Marshal.ReleaseComObject(enumerator); }
            return devices;
        }

        static void AddDevices(IDeviceEnumerator enumerator, List<AudioSource> result, bool loopback)
        {
            IDeviceCollection collection;
            enumerator.EnumAudioEndpoints(loopback ? 0 : 1, 1, out collection);
            try
            {
                int count;
                collection.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IDevice device;
                    collection.Item(i, out device);
                    try
                    {
                        string id;
                        device.GetId(out id);
                        string name = FriendlyName(device);
                        result.Add(new AudioSource(id, name, loopback));
                    }
                    finally { Marshal.ReleaseComObject(device); }
                }
            }
            finally { Marshal.ReleaseComObject(collection); }
        }

        static string FriendlyName(IDevice device)
        {
            IPropertyStore store;
            device.OpenPropertyStore(0, out store);
            var key = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
            var value = new PropVariant();
            try
            {
                store.GetValue(ref key, out value);
                return value.Type == 31 ? Marshal.PtrToStringUni(value.Value) : null;
            }
            finally
            {
                PropVariantClear(ref value);
                Marshal.ReleaseComObject(store);
            }
        }

        internal static IntPtr OpenClient(string id)
        {
            var enumerator = CreateEnumerator();
            try
            {
                IDevice device;
                enumerator.GetDevice(id, out device);
                try
                {
                    var iid = new Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2");
                    IntPtr client;
                    device.Activate(ref iid, 23, IntPtr.Zero, out client);
                    return client;
                }
                finally { Marshal.ReleaseComObject(device); }
            }
            finally { Marshal.ReleaseComObject(enumerator); }
        }

        static IDeviceEnumerator CreateEnumerator()
        {
            return (IDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("bcde0395-e52f-467c-8e3d-c4579291692e")));
        }

        [StructLayout(LayoutKind.Sequential)] struct PropertyKey { internal Guid Format; internal int Id; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] struct PropVariant
        {
            [FieldOffset(0)] internal ushort Type;
            [FieldOffset(8)] internal IntPtr Value;
        }

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);

        [ComImport, Guid("a95664d2-9614-4f35-a746-de8db63617e6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, int stateMask, out IDeviceCollection devices);
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
        }

        [ComImport, Guid("0bd7a1be-7a1a-44db-8397-cc5392387b5e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceCollection
        {
            void GetCount(out int count);
            void Item(int index, out IDevice device);
        }

        [ComImport, Guid("d666063f-1587-4e43-81f1-b948e807363f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void Activate(ref Guid iid, int context, IntPtr activationParameters, out IntPtr instance);
            void OpenPropertyStore(int mode, out IPropertyStore store);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(out int count);
            void GetAt(int index, out PropertyKey key);
            void GetValue(ref PropertyKey key, out PropVariant value);
        }
    }

    sealed class AudioCaptureException : Exception
    {
        internal AudioCaptureException(string operation, Exception cause) : base(operation + ": " + cause.Message, cause) { }
    }

    sealed class AudioCapture : IDisposable
    {
        internal const int SampleRate = 48000, Channels = 2, BlockSize = Channels * 2;
        const int BufferGap = SampleRate / 5;
        const long TicksPerSecond = TimeSpan.TicksPerSecond;
        IntPtr client, capture;
        GetPacketSize getPacketSize;
        GetBuffer getBuffer;
        ReleaseBuffer releaseBuffer;
        bool started;
        long qpcOrigin, framesWritten;

        internal AudioCapture(CapturePlan plan)
        {
            try
            {
                client = AudioSource.OpenClient(plan.AudioDevice);
                var format = new WaveFormat
                {
                    Tag = 1, Channels = Channels, SampleRate = SampleRate, Bits = 16,
                    BlockAlign = BlockSize, BytesPerSecond = SampleRate * BlockSize
                };
                const uint AutoConvertPcm = 0x80000000, SrcDefaultQuality = 0x08000000, Loopback = 0x00020000;
                uint flags = AutoConvertPcm | SrcDefaultQuality | (plan.AudioLoopback ? Loopback : 0);
                Mp4Writer.Check(Mp4Writer.Method<Initialize>(client, 3)(client, 0, flags,
                    TicksPerSecond, 0, ref format, IntPtr.Zero), "IAudioClient.Initialize");
                var iid = new Guid("c8adbd64-e71e-48a0-a4de-185c395cd317");
                Mp4Writer.Check(Mp4Writer.Method<GetService>(client, 14)(client, ref iid, out capture), "IAudioClient.GetService");
                getBuffer = Mp4Writer.Method<GetBuffer>(capture, 3);
                releaseBuffer = Mp4Writer.Method<ReleaseBuffer>(capture, 4);
                getPacketSize = Mp4Writer.Method<GetPacketSize>(capture, 5);
            }
            catch (Exception ex)
            {
                Dispose();
                throw new AudioCaptureException("WASAPI", ex);
            }
        }

        internal void Start()
        {
            try
            {
                qpcOrigin = (long)(Stopwatch.GetTimestamp() * ((double)TicksPerSecond / Stopwatch.Frequency));
                Mp4Writer.Check(Mp4Writer.Method<Control>(client, 10)(client), "IAudioClient.Start");
                started = true;
            }
            catch (COMException ex) { throw new AudioCaptureException("WASAPI", ex); }
        }

        internal void Drain(Mp4Writer writer, long elapsed, bool final)
        {
            long end = elapsed * SampleRate / TicksPerSecond;
            try
            {
                int packet;
                while (true)
                {
                    Mp4Writer.Check(getPacketSize(capture, out packet), "IAudioCaptureClient.GetNextPacketSize");
                    if (packet == 0) break;

                    IntPtr data;
                    int count, flags;
                    long qpc;
                    int hr = getBuffer(capture, out data, out count, out flags, IntPtr.Zero, out qpc);
                    Mp4Writer.Check(hr, "IAudioCaptureClient.GetBuffer");
                    if (count == 0) break;
                    try
                    {
                        const int Discontinuity = 1, Silent = 2, TimestampError = 4;
                        long start = framesWritten;
                        if ((flags & TimestampError) == 0 && qpc > 0)
                        {
                            long position = (qpc - qpcOrigin) * SampleRate / TicksPerSecond;
                            // Trust packet continuity through small clock differences and jitter.
                            if (framesWritten == 0 || (flags & Discontinuity) != 0 ||
                                Math.Abs(position - framesWritten) > SampleRate / 250)
                                start = Math.Min(end, position);
                        }
                        WriteSilence(writer, start);
                        int skipped = (int)Math.Min(count, Math.Max(0, framesWritten - start));
                        int available = count - skipped;
                        if (final) available = (int)Math.Min(available, Math.Max(0, end - framesWritten));
                        if (available > 0)
                        {
                            if ((flags & Silent) != 0) data = IntPtr.Zero;
                            else data = IntPtr.Add(data, skipped * BlockSize);
                            Write(writer, data, available);
                        }
                    }
                    finally { Mp4Writer.Check(releaseBuffer(capture, count), "IAudioCaptureClient.ReleaseBuffer"); }
                }

                // A quiet playback endpoint may send no packets at all.
                WriteSilence(writer, final ? end : end - BufferGap);
            }
            catch (COMException ex) { throw new AudioCaptureException("AAC / WASAPI", ex); }
        }

        void WriteSilence(Mp4Writer writer, long end)
        {
            while (framesWritten < end)
                Write(writer, IntPtr.Zero, (int)Math.Min(end - framesWritten, SampleRate / 10));
        }

        void Write(Mp4Writer writer, IntPtr data, int count)
        {
            long start = framesWritten * TicksPerSecond / SampleRate;
            long end = (framesWritten + count) * TicksPerSecond / SampleRate;
            writer.AppendAudio(data, count * BlockSize, start, end - start);
            framesWritten += count;
        }

        public void Dispose()
        {
            if (started) Mp4Writer.Method<Control>(client, 11)(client);
            Mp4Writer.Release(capture);
            Mp4Writer.Release(client);
            started = false;
            capture = client = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct WaveFormat
        {
            internal short Tag, Channels;
            internal int SampleRate, BytesPerSecond;
            internal short BlockAlign, Bits, ExtraSize;
        }
        delegate int Initialize(IntPtr self, int shareMode, uint flags, long duration,
            long periodicity, ref WaveFormat format, IntPtr session);
        delegate int GetService(IntPtr self, ref Guid iid, out IntPtr service);
        delegate int Control(IntPtr self);
        delegate int GetPacketSize(IntPtr self, out int frames);
        delegate int GetBuffer(IntPtr self, out IntPtr data, out int frames, out int flags, IntPtr position, out long qpc);
        delegate int ReleaseBuffer(IntPtr self, int frames);
    }
}
