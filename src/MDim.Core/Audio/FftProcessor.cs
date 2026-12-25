namespace MDim.Core.Audio;

/// <summary>
/// Allocation-free iterative radix-2 Cooley-Tukey FFT with Hann windowing.
/// </summary>
public sealed class FftProcessor
{
    private readonly int _size;
    private readonly float[] _window;
    private readonly float[] _re;
    private readonly float[] _im;
    private readonly float[] _magnitudes;
    private readonly int[] _bitReverse;

    public int Size => _size;
    public int BinCount => _size / 2;
    public ReadOnlySpan<float> Magnitudes => _magnitudes;

    public FftProcessor(int size = 1024)
    {
        if (size < 64 || (size & (size - 1)) != 0)
            throw new ArgumentException("FFT size must be a power of 2 >= 64.", nameof(size));

        _size = size;
        _window = new float[size];
        _re = new float[size];
        _im = new float[size];
        _magnitudes = new float[size / 2];
        _bitReverse = new int[size];

        int bits = (int)Math.Log2(size);
        for (int i = 0; i < size; i++)
        {
            _window[i] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (size - 1)));
            int rev = 0;
            int x = i;
            for (int b = 0; b < bits; b++)
            {
                rev = (rev << 1) | (x & 1);
                x >>= 1;
            }
            _bitReverse[i] = rev;
        }
    }

    public void Compute(ReadOnlySpan<float> samples)
    {
        int n = _size;
        int copyLen = Math.Min(samples.Length, n);

        for (int i = 0; i < n; i++)
        {
            int dst = _bitReverse[i];
            float v = i < copyLen ? samples[i] * _window[i] : 0f;
            _re[dst] = v;
            _im[dst] = 0f;
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            int half = len >> 1;
            float angleStep = -2f * MathF.PI / len;
            float wMulR = MathF.Cos(angleStep);
            float wMulI = MathF.Sin(angleStep);

            for (int start = 0; start < n; start += len)
            {
                float wr = 1f;
                float wi = 0f;
                for (int k = 0; k < half; k++)
                {
                    int even = start + k;
                    int odd = even + half;

                    float tr = wr * _re[odd] - wi * _im[odd];
                    float ti = wr * _im[odd] + wi * _re[odd];

                    _re[odd] = _re[even] - tr;
                    _im[odd] = _im[even] - ti;
                    _re[even] += tr;
                    _im[even] += ti;

                    float nextWr = wr * wMulR - wi * wMulI;
                    wi = wr * wMulI + wi * wMulR;
                    wr = nextWr;
                }
            }
        }

        // Compensate for Hann window coherent gain (0.5x) so FFT magnitudes match true signal amplitude.
        float scale = 4f / n;
        for (int i = 0; i < _magnitudes.Length; i++)
        {
            float re = _re[i];
            float im = _im[i];
            _magnitudes[i] = MathF.Sqrt(re * re + im * im) * scale;
        }
    }

    public float AverageRange(int sampleRate, float minHz, float maxHz)
    {
        float binHz = (float)sampleRate / _size;
        int lo = Math.Clamp((int)MathF.Floor(minHz / binHz), 1, _magnitudes.Length - 1);
        int hi = Math.Clamp((int)MathF.Ceiling(maxHz / binHz), lo, _magnitudes.Length - 1);

        float sum = 0f;
        for (int i = lo; i <= hi; i++)
            sum += _magnitudes[i];

        return sum / (hi - lo + 1);
    }

    public void FillLogBands(int sampleRate, Span<float> bands, float minHz = 40f, float maxHz = 12000f)
    {
        if (bands.Length == 0)
            return;

        float ratio = MathF.Pow(maxHz / minHz, 1f / bands.Length);
        float fLo = minHz;
        for (int b = 0; b < bands.Length; b++)
        {
            float fHi = fLo * ratio;
            float avg = AverageRange(sampleRate, fLo, fHi);
            // Boost highs gently so visual energy reads evenly across the spectrum.
            float tilt = 1f + (b / (float)bands.Length) * 2.4f;
            bands[b] = Math.Clamp(avg * tilt, 0f, 1f);
            fLo = fHi;
        }
    }
}
