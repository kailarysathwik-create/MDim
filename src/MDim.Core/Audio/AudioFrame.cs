namespace MDim.Core.Audio;

public sealed record AudioFrame(
    float BassLevel,
    float MidLevel,
    float HighLevel,
    float RawBass,
    bool BeatTriggered,
    float[] Bands)
{
    public const int BandCount = 16;

    public static AudioFrame Silent { get; } =
        new(0f, 0f, 0f, 0f, false, new float[BandCount]);
}

public interface IAudioAnalyzer : IDisposable
{
    void Start();
    void Stop();
    bool IsRunning { get; }
    AudioFrame ReadFrame(double nowSeconds);
}
