using MDim.Core.Audio;
using Xunit;

namespace MDim.Core.Tests;

public sealed class AudioDspTests
{
    [Fact]
    public void Fft_DetectsBassSineWaveInLowFrequencyRange()
    {
        const int sampleRate = 48000;
        const int size = 1024;
        var fft = new FftProcessor(size);
        var samples = new float[size];

        for (int i = 0; i < size; i++)
            samples[i] = MathF.Sin(2f * MathF.PI * 100f * i / sampleRate);

        fft.Compute(samples);

        float bass = fft.AverageRange(sampleRate, 40f, 240f);
        float high = fft.AverageRange(sampleRate, 2000f, 8000f);

        Assert.True(bass > 0.1f, $"Expected strong bass energy, got {bass}");
        Assert.True(bass > high * 15f, $"Expected bass >> high, got bass={bass}, high={high}");
    }

    [Fact]
    public void Fft_FillLogBandsOutputsNormalizedBands()
    {
        var fft = new FftProcessor(1024);
        var bands = new float[AudioFrame.BandCount];
        fft.Compute(new float[1024]);
        fft.FillLogBands(48000, bands);

        Assert.All(bands, b => Assert.InRange(b, 0f, 1f));
    }

    [Fact]
    public void BeatDetector_TriggersOnSpikeAndRespectsCooldown()
    {
        var detector = new BeatDetector(cooldownSeconds: 0.25);

        // Warm up baseline
        for (int i = 0; i < 10; i++)
            detector.Update(0.05f, i * 0.02);

        // Sudden bass hit triggers beat
        var (bass1, beat1) = detector.Update(0.45f, 0.30);
        Assert.True(beat1);
        Assert.True(bass1 > 0.2f);

        // Immediate second spike within cooldown must not re-trigger
        var (_, beat2) = detector.Update(0.65f, 0.35);
        Assert.False(beat2);

        // Drop and hit again after cooldown triggers cleanly
        detector.Update(0.04f, 0.45);
        var (_, beat3) = detector.Update(0.55f, 0.65);
        Assert.True(beat3);
    }
}
