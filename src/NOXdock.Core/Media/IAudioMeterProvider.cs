namespace NOXdock.Core.Media;

/// <summary>
/// Samples real-time system audio output intensity into normalized bar levels for waveform visualization.
/// </summary>
public interface IAudioMeterProvider : IDisposable
{
    event Action<IReadOnlyList<double>>? LevelsChanged;

    void StartSampling();

    void StopSampling();
}
