using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AuraPlay
{
    /// <summary>
    /// Ultra-lightweight WASAPI Desktop Audio Loopback analyzer (256-pt Radix-2 FFT -> 16 bands + bass/mid/treble energy).
    /// Powers the audio-reactive ambient screen-edge glow and subtle equalizer across Stage, Wallpaper, and Mini-Player.
    /// Zero external dependencies.
    /// </summary>
    internal sealed class AudioAnalyzer : IDisposable
    {
        private static readonly Guid CLSID_MMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid IID_IMMDeviceEnumerator = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        private static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

        private const uint CLSCTX_ALL = 23;
        private const uint AUDCLNT_SHAREMODE_SHARED = 0;
        private const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;

        [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);
        [DllImport("ole32.dll")] private static extern void CoTaskMemFree(IntPtr pv);
        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetDefaultAudioEndpointFn(IntPtr self, int dataFlow, int role, out IntPtr ppEndpoint);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int DeviceActivateFn(IntPtr self, ref Guid iid, uint clsCtx, IntPtr activationParams, out IntPtr ppInterface);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AudioClientInitFn(IntPtr self, uint shareMode, uint streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr audioSessionGuid);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AudioClientGetMixFormatFn(IntPtr self, out IntPtr ppFormat);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AudioClientNoArgFn(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AudioClientGetServiceFn(IntPtr self, ref Guid riid, out IntPtr ppv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CaptureGetBufferFn(IntPtr self, out IntPtr ppData, out uint pNumFrames, out uint pdwFlags, out ulong devicePos, out ulong qpcPos);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CaptureReleaseBufferFn(IntPtr self, uint numFrames);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CaptureGetNextPacketSizeFn(IntPtr self, out uint pFrames);

        private Thread _thread;
        private volatile bool _running;
        private readonly object _lock = new object();
        private readonly float[] _bands16 = new float[16];
        private float _bass;
        private float _mid;
        private float _treble;
        private float _energy;
        private float _flux;

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(CaptureLoop) { IsBackground = true, Name = "AuraPlay-AudioLoopback" };
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            try { _thread?.Join(350); } catch { }
            _thread = null;
        }

        public void GetSnapshot(out float bass, out float mid, out float treble, out float energy, out float flux, float[] dst16)
        {
            lock (_lock)
            {
                bass = _bass;
                mid = _mid;
                treble = _treble;
                energy = _energy;
                flux = _flux;
                if (dst16 != null && dst16.Length >= 16)
                {
                    Array.Copy(_bands16, dst16, 16);
                }
            }
        }

        private static T GetVTable<T>(IntPtr comPtr, int slot) where T : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(comPtr);
            IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(fnPtr, typeof(T)) as T;
        }

        private void CaptureLoop()
        {
            CoInitializeEx(IntPtr.Zero, 0);
            IntPtr enumerator = IntPtr.Zero;
            IntPtr device = IntPtr.Zero;
            IntPtr audioClient = IntPtr.Zero;
            IntPtr captureClient = IntPtr.Zero;
            IntPtr mixFormatPtr = IntPtr.Zero;

            try
            {
                Guid clsid = CLSID_MMDeviceEnumerator;
                Guid iidEnum = IID_IMMDeviceEnumerator;
                if (CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_ALL, ref iidEnum, out enumerator) != 0 || enumerator == IntPtr.Zero)
                    return;

                var getEndpoint = GetVTable<GetDefaultAudioEndpointFn>(enumerator, 4);
                if (getEndpoint(enumerator, 0 /* eRender */, 1 /* eMultimedia */, out device) != 0 || device == IntPtr.Zero)
                    return;

                Guid iidClient = IID_IAudioClient;
                var activate = GetVTable<DeviceActivateFn>(device, 3);
                if (activate(device, ref iidClient, CLSCTX_ALL, IntPtr.Zero, out audioClient) != 0 || audioClient == IntPtr.Zero)
                    return;

                var getMix = GetVTable<AudioClientGetMixFormatFn>(audioClient, 8);
                if (getMix(audioClient, out mixFormatPtr) != 0 || mixFormatPtr == IntPtr.Zero)
                    return;

                var wf = (WAVEFORMATEX)Marshal.PtrToStructure(mixFormatPtr, typeof(WAVEFORMATEX));
                int channels = Math.Max(1, (int)wf.nChannels);
                bool isFloat = wf.wFormatTag == 3 || (wf.wFormatTag == 0xFFFE && wf.wBitsPerSample == 32);

                var initClient = GetVTable<AudioClientInitFn>(audioClient, 3);
                if (initClient(audioClient, AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, 500000, 0, mixFormatPtr, IntPtr.Zero) != 0)
                    return;

                Guid iidCapture = IID_IAudioCaptureClient;
                var getService = GetVTable<AudioClientGetServiceFn>(audioClient, 14);
                if (getService(audioClient, ref iidCapture, out captureClient) != 0 || captureClient == IntPtr.Zero)
                    return;

                var startFn = GetVTable<AudioClientNoArgFn>(audioClient, 10);
                if (startFn(audioClient) != 0) return;

                var getNextPkt = GetVTable<CaptureGetNextPacketSizeFn>(captureClient, 5);
                var getBuf = GetVTable<CaptureGetBufferFn>(captureClient, 3);
                var relBuf = GetVTable<CaptureReleaseBufferFn>(captureClient, 4);

                const int N = 256;
                float[] ring = new float[N];
                int ringIdx = 0;
                double[] re = new double[N];
                double[] im = new double[N];
                float[] smooth = new float[16];
                double[] hann = new double[N];
                float[] floatScratch = new float[4096];
                short[] shortScratch = new short[4096];
                for (int i = 0; i < N; i++)
                    hann[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (N - 1)));

                bool wasSilent = false;
                while (_running)
                {
                    uint packetFrames = 0;
                    getNextPkt(captureClient, out packetFrames);
                    bool gotSamples = false;

                    while (packetFrames > 0 && _running)
                    {
                        IntPtr dataPtr;
                        uint numFrames, flags;
                        ulong devPos, qpcPos;
                        if (getBuf(captureClient, out dataPtr, out numFrames, out flags, out devPos, out qpcPos) != 0)
                            break;

                        bool silent = (flags & 0x2) != 0 || dataPtr == IntPtr.Zero;
                        if (!silent && numFrames > 0)
                        {
                            gotSamples = true;
                            int stride = wf.nBlockAlign;
                            int takeFrames = (int)Math.Min(numFrames, (uint)N);
                            int startFrame = (int)numFrames - takeFrames;
                            int totalSamples = takeFrames * channels;

                            if (isFloat && stride == channels * 4)
                            {
                                if (floatScratch.Length < totalSamples) floatScratch = new float[totalSamples];
                                Marshal.Copy(IntPtr.Add(dataPtr, startFrame * stride), floatScratch, 0, totalSamples);
                                float invCh = 1f / channels;
                                for (int f = 0; f < takeFrames; f++)
                                {
                                    float s = 0f;
                                    int idx = f * channels;
                                    for (int c = 0; c < channels; c++) s += floatScratch[idx + c];
                                    ring[ringIdx] = s * invCh;
                                    ringIdx = (ringIdx + 1) & (N - 1);
                                }
                            }
                            else if (wf.wBitsPerSample == 16 && stride == channels * 2)
                            {
                                if (shortScratch.Length < totalSamples) shortScratch = new short[totalSamples];
                                Marshal.Copy(IntPtr.Add(dataPtr, startFrame * stride), shortScratch, 0, totalSamples);
                                float invCh = 1f / (channels * 32768f);
                                for (int f = 0; f < takeFrames; f++)
                                {
                                    float s = 0f;
                                    int idx = f * channels;
                                    for (int c = 0; c < channels; c++) s += shortScratch[idx + c];
                                    ring[ringIdx] = s * invCh;
                                    ringIdx = (ringIdx + 1) & (N - 1);
                                }
                            }
                        }

                        relBuf(captureClient, numFrames);
                        getNextPkt(captureClient, out packetFrames);
                    }

                    if (gotSamples)
                    {
                        wasSilent = false;
                        for (int i = 0; i < N; i++)
                        {
                            re[i] = ring[(ringIdx + i) & (N - 1)] * hann[i];
                            im[i] = 0.0;
                        }
                        Fft256(re, im);

                        float bassAcc = 0f, midAcc = 0f, trebAcc = 0f, totalAcc = 0f, fluxAcc = 0f;
                        int binStart = 1;
                        for (int b = 0; b < 16; b++)
                        {
                            int binEnd = Math.Min(N / 2 - 1, Math.Max(binStart + 1, (int)Math.Round(Math.Pow(N / 2.0, (b + 1) / 16.0))));
                            double magSum = 0;
                            int count = 0;
                            for (int k = binStart; k <= binEnd; k++)
                            {
                                double m = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / (N * 0.25);
                                magSum += m;
                                count++;
                            }
                            binStart = Math.Min(N / 2 - 2, binEnd);
                            float val = count > 0 ? (float)(magSum / count) : 0f;
                            val = (float)Math.Pow(Math.Min(1.0, val * (2.6 + b * 0.18)), 0.72);
                            float prev = smooth[b];
                            smooth[b] = val > prev
                                ? prev * 0.42f + val * 0.58f
                                : prev * 0.78f + val * 0.22f;
                            float delta = val - prev;
                            if (delta > 0f) fluxAcc += delta * (b < 5 ? 1.6f : 1.0f);
                            if (b < 4) bassAcc += smooth[b];
                            else if (b < 11) midAcc += smooth[b];
                            else trebAcc += smooth[b];
                            totalAcc += smooth[b];
                        }

                        lock (_lock)
                        {
                            Array.Copy(smooth, _bands16, 16);
                            _bass = Math.Min(1f, bassAcc / 4f);
                            _mid = Math.Min(1f, midAcc / 7f);
                            _treble = Math.Min(1f, trebAcc / 5f);
                            _energy = Math.Min(1f, totalAcc / 16f);
                            _flux = Math.Min(1f, fluxAcc / 4.2f);
                        }
                    }
                    else
                    {
                        if (!wasSilent)
                        {
                            bool stillActive;
                            lock (_lock)
                            {
                                for (int i = 0; i < 16; i++)
                                {
                                    smooth[i] *= 0.80f;
                                    if (smooth[i] < 0.002f) smooth[i] = 0f;
                                    _bands16[i] = smooth[i];
                                }
                                _bass = _bass < 0.002f ? 0f : _bass * 0.80f;
                                _mid = _mid < 0.002f ? 0f : _mid * 0.80f;
                                _treble = _treble < 0.002f ? 0f : _treble * 0.80f;
                                _energy = _energy < 0.002f ? 0f : _energy * 0.80f;
                                _flux = _flux < 0.002f ? 0f : _flux * 0.68f;
                                stillActive = _energy > 0f || _bass > 0f;
                            }
                            if (!stillActive) wasSilent = true;
                        }
                    }

                    // Active: ~19Hz (matches 15Hz UI broadcast with zero redundant FFTs); Idle/Silent: 5Hz (0% CPU!)
                    Thread.Sleep(wasSilent ? 200 : 52);
                }

                var stopFn = GetVTable<AudioClientNoArgFn>(audioClient, 11);
                stopFn(audioClient);
            }
            catch { }
            finally
            {
                if (mixFormatPtr != IntPtr.Zero) CoTaskMemFree(mixFormatPtr);
                if (captureClient != IntPtr.Zero) Marshal.Release(captureClient);
                if (audioClient != IntPtr.Zero) Marshal.Release(audioClient);
                if (device != IntPtr.Zero) Marshal.Release(device);
                if (enumerator != IntPtr.Zero) Marshal.Release(enumerator);
                CoUninitialize();
            }
        }

        private static void Fft256(double[] re, double[] im)
        {
            const int n = 256;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                double wlenR = Math.Cos(ang), wlenI = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double wr = 1.0, wi = 0.0;
                    int half = len >> 1;
                    for (int j = 0; j < half; j++)
                    {
                        double ur = re[i + j], ui = im[i + j];
                        double vr = re[i + j + half] * wr - im[i + j + half] * wi;
                        double vi = re[i + j + half] * wi + im[i + j + half] * wr;
                        re[i + j] = ur + vr;
                        im[i + j] = ui + vi;
                        re[i + j + half] = ur - vr;
                        im[i + j + half] = ui - vi;
                        double nwr = wr * wlenR - wi * wlenI;
                        wi = wr * wlenI + wi * wlenR;
                        wr = nwr;
                    }
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
