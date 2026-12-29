using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace SmartByMarco
{
    sealed class Mp4Writer : IDisposable
    {
        internal const int Fps = 30;
        internal const long FrameDuration = 10000000 / Fps;
        static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        static readonly Guid Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        static readonly Guid FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        static readonly Guid FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        static readonly Guid PixelAspectRatio = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        static readonly Guid InterlaceMode = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        static readonly Guid AverageBitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        static readonly Guid EnableHardware = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
        static readonly Guid MpegProfile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036");
        static readonly Guid Video = FourCC("vids");

        static readonly Guid Audio = FourCC("auds");
        static readonly Guid AudioChannels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        static readonly Guid AudioRate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        static readonly Guid AudioByteRate = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        static readonly Guid AudioBlockAlign = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");
        static readonly Guid AudioBits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");

        IntPtr writer;
        int audioStream;
        int stream;
        bool started;
        readonly int sampleSize;
        WriteSample writeSample;

        internal Mp4Writer(CapturePlan plan, string path, bool hardware)
        {
            sampleSize = plan.Output.Width * plan.Output.Height * 3 / 2;
            IntPtr attributes = IntPtr.Zero, input = IntPtr.Zero, output = IntPtr.Zero;
            Check(MFStartup(0x00020070, 0), "MFStartup");
            started = true;
            try
            {
                Check(MFCreateAttributes(out attributes, 1), "MFCreateAttributes");
                Set32(attributes, EnableHardware, hardware ? 1 : 0);
                Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out writer), "MP4");
                output = CreateType(plan, FourCC(plan.Hevc ? "HEVC" : "H264"));
                int bitrate = (int)Math.Max(500000, Math.Min(50000000, plan.Output.Width * (long)plan.Output.Height * (plan.Hevc ? 4 : 6)));
                Set32(output, AverageBitrate, bitrate);
                if (plan.Hevc) Set32(output, MpegProfile, 1);
                Check(Method<AddStream>(writer, 3)(writer, output, out stream), "AddStream");
                input = CreateType(plan, FourCC("NV12"));
                Check(Method<SetInput>(writer, 4)(writer, stream, input, IntPtr.Zero), "SetInputMediaType " + (plan.Hevc ? "H.265" : "H.264"));
                if (plan.HasAudio) AddAudioStream();
                Check(Method<NoArguments>(writer, 5)(writer), "BeginWriting");
                writeSample = Method<WriteSample>(writer, 6);
            }
            catch { Dispose(); throw; }
            finally
            {
                Release(attributes);
                Release(input);
                Release(output);
            }
        }

        static IntPtr CreateType(CapturePlan plan, Guid subtype)
        {
            IntPtr type;
            Check(MFCreateMediaType(out type), "MFCreateMediaType");
            try
            {
                SetGuid(type, MajorType, Video);
                SetGuid(type, Subtype, subtype);
                Set32(type, InterlaceMode, 2);
                Set64(type, FrameSize, plan.Output.Width, plan.Output.Height);
                Set64(type, FrameRate, Fps, 1);
                Set64(type, PixelAspectRatio, 1, 1);
                return type;
            }
            catch { Release(type); throw; }
        }

        void AddAudioStream()
        {
            IntPtr input = IntPtr.Zero, output = IntPtr.Zero;
            try
            {
                output = CreateAudioType(true);
                Check(Method<AddStream>(writer, 3)(writer, output, out audioStream), "AddStream AAC");
                input = CreateAudioType(false);
                Check(Method<SetInput>(writer, 4)(writer, audioStream, input, IntPtr.Zero), "SetInputMediaType PCM");
            }
            catch (COMException ex) { throw new AudioCaptureException("AAC", ex); }
            finally
            {
                Release(input);
                Release(output);
            }
        }

        static IntPtr CreateAudioType(bool encoded)
        {
            IntPtr type;
            Check(MFCreateMediaType(out type), "MFCreateMediaType");
            try
            {
                SetGuid(type, MajorType, Audio);
                SetGuid(type, Subtype, new Guid(encoded ? 0x1610 : 1, 0, 0x10,
                    0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71));
                Set32(type, AudioChannels, AudioCapture.Channels);
                Set32(type, AudioRate, AudioCapture.SampleRate);
                Set32(type, AudioBits, 16);
                Set32(type, AudioByteRate, encoded ? 16000 : AudioCapture.SampleRate * AudioCapture.BlockSize);
                if (!encoded) Set32(type, AudioBlockAlign, AudioCapture.BlockSize);
                return type;
            }
            catch { Release(type); throw; }
        }

        static Guid FourCC(string value)
        {
            int code = value[0] | value[1] << 8 | value[2] << 16 | value[3] << 24;
            return new Guid(code, 0, 0x10, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71);
        }

        static void Set32(IntPtr type, Guid key, int value)
        {
            Check(Method<SetUInt32>(type, 21)(type, ref key, value), "SetUINT32 " + key);
        }

        static void Set64(IntPtr type, Guid key, int hi, int lo)
        {
            Check(Method<SetUInt64>(type, 22)(type, ref key, ((long)hi << 32) | (uint)lo), "SetUINT64 " + key);
        }

        static void SetGuid(IntPtr type, Guid key, Guid value)
        {
            Check(Method<GuidPair>(type, 24)(type, ref key, ref value), "SetGUID " + key);
        }

        internal void Append(DesktopFrames frames, long time, long duration)
        {
            WriteStream(stream, sampleSize, time, duration, frames.CopyNv12);
        }

        internal unsafe void AppendAudio(IntPtr data, int length, long time, long duration)
        {
            WriteStream(audioStream, length, time, duration, destination =>
            {
                if (data != IntPtr.Zero)
                    Buffer.MemoryCopy((void*)data, (void*)destination, length, length);
                else
                {
                    int* silence = (int*)destination;
                    for (int i = 0; i < length / sizeof(int); i++) silence[i] = 0;
                }
            });
        }

        void WriteStream(int streamIndex, int length, long time, long duration, Action<IntPtr> fill)
        {
            IntPtr sample = IntPtr.Zero, buffer = IntPtr.Zero;
            try
            {
                Check(MFCreateSample(out sample), "MFCreateSample");
                Check(MFCreateMemoryBuffer(length, out buffer), "MFCreateMemoryBuffer");
                IntPtr bytes;
                Check(Method<LockBuffer>(buffer, 3)(buffer, out bytes, IntPtr.Zero, IntPtr.Zero), "Lock");
                try { fill(bytes); }
                finally { Check(Method<NoArguments>(buffer, 4)(buffer), "Unlock"); }
                Check(Method<IntArgument>(buffer, 6)(buffer, length), "SetCurrentLength");
                Check(Method<LongArgument>(sample, 36)(sample, time), "SetSampleTime");
                Check(Method<LongArgument>(sample, 38)(sample, duration), "SetSampleDuration");
                Check(Method<PointerArgument>(sample, 42)(sample, buffer), "AddBuffer");
                Check(writeSample(writer, streamIndex, sample), "WriteSample");
            }
            finally { Release(buffer); Release(sample); }
        }

        internal void Finish() { Check(Method<NoArguments>(writer, 11)(writer), "Finalize"); }

        public void Dispose()
        {
            Release(writer);
            writer = IntPtr.Zero;
            if (started) MFShutdown();
            started = false;
        }

        internal static void Release(IntPtr value) { if (value != IntPtr.Zero) Marshal.Release(value); }

        internal static void Check(int result, string call)
        {
            if (result < 0) throw new COMException(call + " (0x" + result.ToString("X8") + ")", result);
        }

        // COM vtable slots include the three IUnknown entries.
        internal static T Method<T>(IntPtr instance, int slot) where T : class
        {
            IntPtr table = Marshal.ReadIntPtr(instance);
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, slot * IntPtr.Size), typeof(T)) as T;
        }

        delegate int GuidPair(IntPtr instance, ref Guid key, ref Guid value);
        delegate int SetUInt32(IntPtr instance, ref Guid key, int value);
        delegate int SetUInt64(IntPtr instance, ref Guid key, long value);
        delegate int NoArguments(IntPtr instance);
        delegate int LongArgument(IntPtr instance, long value);
        delegate int IntArgument(IntPtr instance, int value);
        delegate int PointerArgument(IntPtr instance, IntPtr value);
        delegate int LockBuffer(IntPtr instance, out IntPtr bytes, IntPtr maxLength, IntPtr length);
        delegate int AddStream(IntPtr instance, IntPtr type, out int index);
        delegate int SetInput(IntPtr instance, int index, IntPtr type, IntPtr parameters);
        delegate int WriteSample(IntPtr instance, int index, IntPtr sample);

        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr attributes, int size);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr type);
        [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr sample);
        [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int bytes, out IntPtr buffer);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int MFCreateSinkWriterFromURL(string path, IntPtr stream, IntPtr attributes, out IntPtr writer);
    }

    static class Recording
    {
        internal static void Run(CapturePlan plan, string path,
            ManualResetEvent stop, Action ready)
        {
            string pending = Path.ChangeExtension(path, ".partial.mp4");
            bool finalized = false;
            try
            {
                using (var frames = new DesktopFrames(plan))
                using (var audio = plan.HasAudio ? new AudioCapture(plan) : null)
                {
                    Mp4Writer encoder;
                    try { encoder = new Mp4Writer(plan, pending, true); }
                    catch (COMException)
                    {
                        if (File.Exists(pending)) File.Delete(pending);
                        encoder = new Mp4Writer(plan, pending, false);
                    }
                    using (encoder)
                    {
                        if (audio != null) audio.Start();
                        var timer = Stopwatch.StartNew();
                        long frameTime = 0;
                        long videoEnd = 0;
                        bool wrote = false;
                        try
                        {
                            do
                            {
                                frames.Grab();
                                encoder.Append(frames, frameTime, Mp4Writer.FrameDuration);
                                if (!wrote) { wrote = true; ready(); }
                                videoEnd = frameTime + Mp4Writer.FrameDuration;
                                if (audio != null) audio.Drain(encoder, timer.Elapsed.Ticks, false);
                                long next = videoEnd;
                                int wait = (int)((next - timer.Elapsed.Ticks) / TimeSpan.TicksPerMillisecond);
                                if (wait > 0) stop.WaitOne(wait);
                                frameTime = Math.Max(next, timer.Elapsed.Ticks);
                            }
                            while (!stop.WaitOne(0));
                            if (audio != null) audio.Drain(encoder, videoEnd, true);
                        }
                        finally
                        {
                            if (wrote)
                            {
                                encoder.Finish();
                                finalized = true;
                            }
                        }
                    }
                }
            }
            finally
            {
                if (finalized) File.Move(pending, path);
                else if (File.Exists(pending)) File.Delete(pending);
            }
        }
    }
}
