using System.Runtime.InteropServices;
using NAudio.Wave;

namespace WinUtilSwitchboard;

/// <summary>
/// Records the sound of one process (and its children), or of everything except one process.
/// This is the Windows "process loopback" feature (Windows 10 version 2004 and later). NAudio does not wrap it,
/// so the few COM interfaces it needs are declared here.
/// </summary>
static class ProcessLoopback
{
    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompletionHandler { void ActivateCompleted(IAsyncOp op); }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAsyncOp { void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object iface); }

    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileObject { }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int shareMode, uint flags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint frames);
        void IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        void ReleaseBuffer(uint frames);
        void GetNextPacketSize(out uint frames);
    }

    sealed class Handler : ICompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Done = new();
        public void ActivateCompleted(IAsyncOp op) => Done.Set();
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid iid,
        IntPtr activationParams, ICompletionHandler handler, out IAsyncOp op);

    /// <summary>Blocks, handing 48 kHz stereo float bytes to <paramref name="onData"/>, until <paramref name="keepGoing"/> says stop.</summary>
    public static void Capture(int pid, bool includeTree, Action<byte[], int> onData, Func<bool> keepGoing)
    {
        // AUDIOCLIENT_ACTIVATION_PARAMS { type = process loopback (1), pid, mode (0 = this process tree, 1 = everything else) }
        // wrapped in a PROPVARIANT of type VT_BLOB (65): { vt at 0, blob size at 8, blob pointer at 16 }.
        IntPtr prm = Marshal.AllocHGlobal(12), pv = Marshal.AllocHGlobal(24), fmt = WaveFormat.MarshalToPtr(Audio.Format);
        IAudioClient? client = null;
        try
        {
            Marshal.WriteInt32(prm, 0, 1);
            Marshal.WriteInt32(prm, 4, pid);
            Marshal.WriteInt32(prm, 8, includeTree ? 0 : 1);
            for (int i = 0; i < 24; i += 8) Marshal.WriteInt64(pv, i, 0);
            Marshal.WriteInt16(pv, 0, 65);
            Marshal.WriteInt32(pv, 8, 12);
            Marshal.WriteIntPtr(pv, 16, prm);

            var handler = new Handler();
            var iid = typeof(IAudioClient).GUID;
            ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", ref iid, pv, handler, out var op);
            if (!handler.Done.Wait(5000)) throw new TimeoutException("Windows did not answer the capture request.");
            op.GetActivateResult(out int hr, out object obj);
            Marshal.ThrowExceptionForHR(hr);
            client = (IAudioClient)obj;

            const uint Loopback = 0x00020000, AutoConvert = 0x80000000, GoodResample = 0x08000000;
            client.Initialize(0, Loopback | AutoConvert | GoodResample, 200000, 0, fmt, IntPtr.Zero);
            var capIid = typeof(IAudioCaptureClient).GUID;
            client.GetService(ref capIid, out object capObj);
            var cap = (IAudioCaptureClient)capObj;
            client.Start();

            var tmp = new byte[Engine.Rate * 8];
            while (keepGoing())
            {
                Thread.Sleep(5);
                for (cap.GetNextPacketSize(out uint next); next > 0; cap.GetNextPacketSize(out next))
                {
                    cap.GetBuffer(out IntPtr data, out uint frames, out uint flags, out _, out _);
                    int n = Math.Min((int)frames * 8, tmp.Length);
                    if ((flags & 2) != 0) Array.Clear(tmp, 0, n);   // flag 2 = "this packet is silence"
                    else Marshal.Copy(data, tmp, 0, n);
                    cap.ReleaseBuffer(frames);
                    onData(tmp, n);
                }
            }
            client.Stop();
        }
        finally
        {
            if (client != null) Marshal.ReleaseComObject(client);
            Marshal.FreeHGlobal(prm); Marshal.FreeHGlobal(pv); Marshal.FreeHGlobal(fmt);
        }
    }
}
