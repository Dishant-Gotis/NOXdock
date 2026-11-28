using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using NOXdock.Core.Media;

namespace NOXdock.Platform.Windows.Media;

/// <summary>
/// Samples real-time Windows master audio peak levels via Core Audio <see cref="IAudioMeterInformation"/>
/// and shapes them into 6 smooth, beat-reactive waveform bar intensities.
/// </summary>
public sealed partial class WindowsAudioMeterProvider : IAudioMeterProvider
{
    private const int BarCount = 6;
    private const int SampleIntervalMs = 33;
    private const uint ClsCtxAll = 23;

    private static readonly Guid _clsidMmDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid _iidImmDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private static readonly Guid _iidIAudioMeterInformation = new("C02216F6-8C67-4B5B-9D00-D008E73E0064");

    private readonly double[] _smoothedBars = new double[BarCount];
    private readonly float[] _channelPeaks = new float[2];
    private readonly Lock _gate = new();

    private IAudioMeterInformation? _meter;
    private Timer? _timer;
    private float _prevPeak;
    private double _slowEnvelope;
    private bool _running;
    private bool _disposed;

    public event Action<IReadOnlyList<double>>? LevelsChanged;

    public void StartSampling()
    {
        lock (_gate)
        {
            if (_disposed || _running)
            {
                return;
            }

            _running = true;
            _timer = new Timer(OnSampleTick, null, 0, SampleIntervalMs);
        }
    }

    public void StopSampling()
    {
        lock (_gate)
        {
            _running = false;
            _timer?.Dispose();
            _timer = null;
            _meter = null;
        }
    }

    private void OnSampleTick(object? state)
    {
        if (_disposed || !_running)
        {
            return;
        }

        try
        {
            _meter ??= AcquireDefaultAudioMeter();
            if (_meter is null)
            {
                DecayToSilence();
                return;
            }

            _meter.GetPeakValue(out float masterPeak);
            float leftPeak = masterPeak;
            float rightPeak = masterPeak;

            _meter.GetMeteringChannelCount(out uint channelCount);
            if (channelCount >= 2)
            {
                _meter.GetChannelsPeakValues(2, _channelPeaks);
                leftPeak = _channelPeaks[0];
                rightPeak = _channelPeaks[1];
            }

            UpdateWaveformBars(masterPeak, leftPeak, rightPeak);
        }
        catch (COMException)
        {
            _meter = null;
            DecayToSilence();
        }
        catch (Exception)
        {
            DecayToSilence();
        }
    }

    private void UpdateWaveformBars(float masterPeak, float leftPeak, float rightPeak)
    {
        double transient = Math.Clamp((masterPeak - _prevPeak) * 2.4, 0.0, 1.0);
        _prevPeak = masterPeak;

        double boostedMaster = Math.Clamp(Math.Pow(masterPeak, 0.72) * 1.15, 0.0, 1.0);
        double boostedLeft = Math.Clamp(Math.Pow(leftPeak, 0.72) * 1.15, 0.0, 1.0);
        double boostedRight = Math.Clamp(Math.Pow(rightPeak, 0.72) * 1.15, 0.0, 1.0);

        _slowEnvelope = (_slowEnvelope * 0.85) + (boostedMaster * 0.15);

        ReadOnlySpan<double> targets =
        [
            Math.Clamp((boostedLeft * 0.42) + (_slowEnvelope * 0.35), 0.0, 1.0),
            Math.Clamp((boostedLeft * 0.72) + (transient * 0.28), 0.0, 1.0),
            Math.Clamp((boostedMaster * 0.88) + (transient * 0.42), 0.0, 1.0),
            Math.Clamp((boostedRight * 0.82) + (transient * 0.36), 0.0, 1.0),
            Math.Clamp((boostedRight * 0.62) + (_slowEnvelope * 0.25), 0.0, 1.0),
            Math.Clamp((boostedRight * 0.32) + (_slowEnvelope * 0.22), 0.0, 1.0)
        ];

        double[] snapshot = new double[BarCount];
        for (int i = 0; i < BarCount; i++)
        {
            double target = targets[i];
            double rate = target > _smoothedBars[i] ? 0.68 : 0.24;
            _smoothedBars[i] += (target - _smoothedBars[i]) * rate;
            snapshot[i] = _smoothedBars[i] < 0.01 ? 0.0 : _smoothedBars[i];
        }

        LevelsChanged?.Invoke(snapshot);
    }

    private void DecayToSilence()
    {
        bool anyNonZero = false;
        double[] snapshot = new double[BarCount];
        for (int i = 0; i < BarCount; i++)
        {
            _smoothedBars[i] *= 0.7;
            if (_smoothedBars[i] < 0.01)
            {
                _smoothedBars[i] = 0.0;
            }
            else
            {
                anyNonZero = true;
            }

            snapshot[i] = _smoothedBars[i];
        }

        if (anyNonZero)
        {
            LevelsChanged?.Invoke(snapshot);
        }
    }

    private static IAudioMeterInformation? AcquireDefaultAudioMeter()
    {
        int hr = CoCreateInstance(_clsidMmDeviceEnumerator, IntPtr.Zero, ClsCtxAll, _iidImmDeviceEnumerator, out var enumerator);
        if (hr != 0 || enumerator is null)
        {
            return null;
        }

        hr = enumerator.GetDefaultAudioEndpoint(dataFlow: 0, role: 1, out var device);
        if (hr != 0 || device is null)
        {
            return null;
        }

        hr = device.Activate(_iidIAudioMeterInformation, ClsCtxAll, IntPtr.Zero, out var meter);
        return hr == 0 ? meter : null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopSampling();
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid rclsid,
        IntPtr pUnkOuter,
        uint dwClsContext,
        in Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IMMDeviceEnumerator? ppv);

    [GeneratedComInterface]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    internal partial interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IntPtr ppDevices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, [MarshalAs(UnmanagedType.Interface)] out IMMDevice? ppEndpoint);
    }

    [GeneratedComInterface]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    internal partial interface IMMDevice
    {
        [PreserveSig]
        int Activate(in Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.Interface)] out IAudioMeterInformation? ppInterface);
    }

    [GeneratedComInterface]
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    internal partial interface IAudioMeterInformation
    {
        [PreserveSig]
        int GetPeakValue(out float pfPeak);

        [PreserveSig]
        int GetMeteringChannelCount(out uint pnChannelCount);

        [PreserveSig]
        int GetChannelsPeakValues(uint u32ChannelCount, [Out, MarshalUsing(CountElementName = nameof(u32ChannelCount))] float[] afPeakValues);
    }
}
