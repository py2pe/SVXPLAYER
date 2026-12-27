// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (c) 2026 PY2PE-Junior
using System.Diagnostics;
using Concentus;
using Concentus.Enums;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SVXPlayer.Protocol;

namespace SVXPlayer.Audio;

public sealed class AudioFileTransmitter : IDisposable
{
    public const int SampleRate = 16000;
    public const int FrameSamples = 320; // 20 ms @ 16 kHz
    private const int Channels = 1;
    private const int MaxOpusPacket = 4000;

    private readonly IOpusEncoder _encoder;

    public event Action<int>? ProgressChanged;
    public event Action<string>? Log;

    public AudioFileTransmitter()
    {
        _encoder = OpusCodecFactory.CreateEncoder(SampleRate, Channels, OpusApplication.OPUS_APPLICATION_AUDIO);
        _encoder.Bitrate = 20000;
        _encoder.Complexity = 9;
        _encoder.UseVBR = true;
    }

    public async Task TransmitAsync(
        string filePath,
        SvxReflectorV2Client client,
        int preKeyMs,
        int postKeyMs,
        int gainPercent,
        CancellationToken ct)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Arquivo de áudio não encontrado.", filePath);
        if (!client.IsReady)
            throw new InvalidOperationException("O SvxReflector ainda não está pronto para transmitir.");

        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is not ".mp3" and not ".wav")
            throw new NotSupportedException("Esta versão aceita somente arquivos MP3 e WAV.");

        using var reader = new AudioFileReader(filePath);
        ISampleProvider mono = reader.WaveFormat.Channels == 1
            ? reader
            : new DownmixToMonoSampleProvider(reader);

        ISampleProvider provider = mono.WaveFormat.SampleRate == SampleRate
            ? mono
            : new WdlResamplingSampleProvider(mono, SampleRate);

        float gain = Math.Clamp(gainPercent / 100f, 0f, 2f);
        if (Math.Abs(gain - 1f) > 0.001f)
            provider = new VolumeSampleProvider(provider) { Volume = gain };

        Log?.Invoke($"Iniciando transmissão: {Path.GetFileName(filePath)}");
        Log?.Invoke($"Origem: {reader.WaveFormat.SampleRate} Hz / {reader.WaveFormat.Channels} canal(is) -> OPUS 16 kHz mono");

        ProgressChanged?.Invoke(0);

        var clock = Stopwatch.StartNew();
        long frameIndex = 0;

        // Pré-chaveamento: envia frames OPUS silenciosos para o reflector abrir o fluxo
        // antes da primeira palavra da gravação.
        int preFrames = Math.Max(0, (int)Math.Ceiling(preKeyMs / 20.0));
        for (int i = 0; i < preFrames; i++)
        {
            ct.ThrowIfCancellationRequested();
            SendPcmFrame(new short[FrameSamples], client);
            frameIndex++;
            await PaceAsync(clock, frameIndex, ct).ConfigureAwait(false);
        }

        float[] floatFrame = new float[FrameSamples];
        short[] pcmFrame = new short[FrameSamples];

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            int totalRead = 0;
            while (totalRead < FrameSamples)
            {
                int read = provider.Read(floatFrame, totalRead, FrameSamples - totalRead);
                if (read <= 0) break;
                totalRead += read;
            }

            if (totalRead <= 0) break;
            if (totalRead < FrameSamples)
                Array.Clear(floatFrame, totalRead, FrameSamples - totalRead);

            for (int i = 0; i < FrameSamples; i++)
            {
                float sample = Math.Clamp(floatFrame[i], -1f, 1f);
                pcmFrame[i] = (short)Math.Round(sample * short.MaxValue);
            }

            SendPcmFrame(pcmFrame, client);
            frameIndex++;

            if (reader.Length > 0)
            {
                int progress = (int)Math.Clamp(reader.Position * 100L / reader.Length, 0L, 100L);
                ProgressChanged?.Invoke(progress);
            }

            await PaceAsync(clock, frameIndex, ct).ConfigureAwait(false);

            if (totalRead < FrameSamples) break;
        }

        int postFrames = Math.Max(0, (int)Math.Ceiling(postKeyMs / 20.0));
        for (int i = 0; i < postFrames; i++)
        {
            ct.ThrowIfCancellationRequested();
            SendPcmFrame(new short[FrameSamples], client);
            frameIndex++;
            await PaceAsync(clock, frameIndex, ct).ConfigureAwait(false);
        }

        ProgressChanged?.Invoke(100);
        Log?.Invoke("Transmissão concluída.");
    }

    private void SendPcmFrame(short[] pcm, SvxReflectorV2Client client)
    {
        byte[] encoded = new byte[MaxOpusPacket];
        int len = _encoder.Encode(pcm, FrameSamples, encoded, encoded.Length);
        if (len <= 0) return;

        client.SendAudio(encoded.AsSpan(0, len));
    }

    private static async Task PaceAsync(Stopwatch clock, long frameIndex, CancellationToken ct)
    {
        double targetMs = frameIndex * 20.0;
        double remaining = targetMs - clock.Elapsed.TotalMilliseconds;
        if (remaining < -500) throw new IOException("Pausa excessiva no envio de áudio; transmissão interrompida.");
        if (remaining > 1.0)
            await Task.Delay(TimeSpan.FromMilliseconds(remaining), ct).ConfigureAwait(false);
    }

    public void Dispose() => _encoder.Dispose();

    private sealed class DownmixToMonoSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly int _channels;
        private float[] _sourceBuffer = Array.Empty<float>();

        public DownmixToMonoSampleProvider(ISampleProvider source)
        {
            _source = source;
            _channels = source.WaveFormat.Channels;
            if (_channels < 2)
                throw new ArgumentException("A fonte precisa ter pelo menos dois canais.", nameof(source));

            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
        }

        public WaveFormat WaveFormat { get; }

        public int Read(float[] buffer, int offset, int count)
        {
            int needed = count * _channels;
            if (_sourceBuffer.Length < needed)
                _sourceBuffer = new float[needed];

            int samplesRead = _source.Read(_sourceBuffer, 0, needed);
            int framesRead = samplesRead / _channels;

            for (int frame = 0; frame < framesRead; frame++)
            {
                float sum = 0f;
                int baseIndex = frame * _channels;
                for (int ch = 0; ch < _channels; ch++)
                    sum += _sourceBuffer[baseIndex + ch];
                buffer[offset + frame] = sum / _channels;
            }

            return framesRead;
        }
    }
}
