using System.Runtime.CompilerServices;
using NAudio.Wave;

namespace MDim.Core.Audio;

/// <summary>
/// Captures system playback audio via WASAPI loopback strictly in memory for FFT visualization.
/// Audio samples are overwritten in a fixed 1024-sample ring buffer and never recorded or saved.
/// </summary>
public sealed class WasapiLoopbackAnalyzer : IAudioAnalyzer
{
    private const int FftSize = 1024;

    private readonly FftProcessor _fft = new(FftSize);
    private readonly BeatDetector _beat = new();
    private readonly float[] _ringBuffer = new float[FftSize];
    private readonly float[] _snapshot = new float[FftSize];
    private readonly float[] _bands = new float[AudioFrame.BandCount];
    private readonly float[] _smoothedBands = new float[AudioFrame.BandCount];
    private readonly Lock _bufferLock = new();

    // NAudio 3.4 marks WasapiLoopbackCapture obsolete in favor of WasapiRecorder,
    // which we keep as-is until a dedicated migration since system-wide loopback works across Spotify & Apple Music.
#pragma warning disable CS0618
    private WasapiLoopbackCapture? _capture;
#pragma warning restore CS0618
    private int _writeIndex;
    private int _sampleRate = 48000;
    private float _smoothedMid;
    private float _smoothedHigh;
    private volatile bool _running;
    private bool _disposed;

    public bool IsRunning => _running;

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_running)
            return;

        _beat.Reset();
#pragma warning disable CS0618
        var capture = new WasapiLoopbackCapture();
#pragma warning restore CS0618
        _sampleRate = capture.WaveFormat.SampleRate;
        capture.DataAvailable += OnDataAvailable;
        capture.RecordingStopped += OnRecordingStopped;

        _capture = capture;
        _running = true;

        try
        {
            capture.StartRecording();
        }
        catch
        {
            _running = false;
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnRecordingStopped;
            capture.Dispose();
            _capture = null;
        }
    }

    public void Stop()
    {
        _running = false;
        var capture = Interlocked.Exchange(ref _capture, null);
        if (capture is null)
            return;

        capture.DataAvailable -= OnDataAvailable;
        capture.RecordingStopped -= OnRecordingStopped;
        try
        {
            capture.StopRecording();
        }
        catch
        {
            // Ignore shutdown races on audio endpoint disconnect.
        }
        capture.Dispose();

        lock (_bufferLock)
        {
            Array.Clear(_ringBuffer);
            _writeIndex = 0;
        }
        _beat.Reset();
        Array.Clear(_smoothedBands);
        _smoothedMid = 0f;
        _smoothedHigh = 0f;
    }

    public AudioFrame ReadFrame(double nowSeconds)
    {
        if (!_running)
            return AudioFrame.Silent;

        lock (_bufferLock)
        {
            int firstLen = FftSize - _writeIndex;
            Array.Copy(_ringBuffer, _writeIndex, _snapshot, 0, firstLen);
            if (_writeIndex > 0)
                Array.Copy(_ringBuffer, 0, _snapshot, firstLen, _writeIndex);
        }

        _fft.Compute(_snapshot);

        float rawBass = _fft.AverageRange(_sampleRate, 40f, 240f);
        float rawMid = _fft.AverageRange(_sampleRate, 240f, 2000f);
        float rawHigh = _fft.AverageRange(_sampleRate, 2000f, 8000f);

        var (bass, beat) = _beat.Update(rawBass, nowSeconds);

        float midTarget = Math.Clamp(rawMid * 5.0f, 0f, 1f);
        float highTarget = Math.Clamp(rawHigh * 9.0f, 0f, 1f);
        _smoothedMid += (midTarget - _smoothedMid) * (midTarget > _smoothedMid ? 0.45f : 0.12f);
        _smoothedHigh += (highTarget - _smoothedHigh) * (highTarget > _smoothedHigh ? 0.45f : 0.12f);

        _fft.FillLogBands(_sampleRate, _bands);
        for (int i = 0; i < _bands.Length; i++)
        {
            float alpha = _bands[i] > _smoothedBands[i] ? 0.55f : 0.16f;
            _smoothedBands[i] += (_bands[i] - _smoothedBands[i]) * alpha;
        }

        return new AudioFrame(bass, _smoothedMid, _smoothedHigh, rawBass, beat, _smoothedBands);
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        var capture = _capture;
        if (capture is null || e.BytesRecorded <= 0)
            return;

        var format = capture.WaveFormat;
        int channels = Math.Max(1, format.Channels);
        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat ||
                       (format is WaveFormatExtensible ext &&
                        ext.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71"));

        lock (_bufferLock)
        {
            if (isFloat && format.BitsPerSample == 32)
            {
                int frameBytes = 4 * channels;
                for (int offset = 0; offset + frameBytes <= e.BytesRecorded; offset += frameBytes)
                {
                    float mono = 0f;
                    for (int ch = 0; ch < channels; ch++)
                        mono += BitConverter.ToSingle(e.Buffer, offset + ch * 4);
                    PushSample(mono / channels);
                }
            }
            else if (format.BitsPerSample == 16)
            {
                int frameBytes = 2 * channels;
                for (int offset = 0; offset + frameBytes <= e.BytesRecorded; offset += frameBytes)
                {
                    float mono = 0f;
                    for (int ch = 0; ch < channels; ch++)
                        mono += BitConverter.ToInt16(e.Buffer, offset + ch * 2) / 32768f;
                    PushSample(mono / channels);
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void PushSample(float sample)
    {
        _ringBuffer[_writeIndex] = sample;
        _writeIndex = (_writeIndex + 1) & (FftSize - 1);
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        _running = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Stop();
    }
}
