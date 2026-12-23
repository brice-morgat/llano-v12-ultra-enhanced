using System.Buffers.Binary;
using System.Diagnostics;
using NAudio.Wave;

namespace LlanoEnhanced;

internal sealed class PlaybackAudio : IDisposable
{
    private readonly WasapiLoopbackCapture capture = new();
    private readonly object gate = new();
    private readonly AudioBands bands;
    private readonly float[] frame;
    private readonly int bytesPerSample;
    private readonly int frameSize;
    private readonly bool floating;
    private long lastPacket;
    private Exception? failure;

    public PlaybackAudio()
    {
        try
        {
            var format = capture.WaveFormat;
            var subtype = (format as WaveFormatExtensible)?.SubFormat;
            floating = format.Encoding == WaveFormatEncoding.IeeeFloat ||
                subtype == new Guid("00000003-0000-0010-8000-00aa00389b71");
            bool pcm = format.Encoding == WaveFormatEncoding.Pcm ||
                subtype == new Guid("00000001-0000-0010-8000-00aa00389b71");
            if (!(floating && format.BitsPerSample == 32 || pcm && format.BitsPerSample is 16 or 24 or 32))
                throw new NotSupportedException($"Format audio WASAPI non pris en charge ({format}).");

            bytesPerSample = format.BitsPerSample / 8;
            frameSize = format.BlockAlign;
            frame = new float[format.Channels];
            bands = new(format.SampleRate, format.Channels);
            capture.DataAvailable += (_, args) => Process(args.Buffer.AsSpan(0, args.BytesRecorded));
            capture.RecordingStopped += (_, args) =>
            {
                lock (gate) failure = args.Exception ?? new IOException("La capture audio s’est arrêtée.");
            };
            capture.StartRecording();
        }
        catch
        {
            capture.Dispose();
            throw;
        }
    }

    public AudioLevels Levels()
    {
        lock (gate)
        {
            if (failure is not null) throw new IOException("La capture de la sortie audio est indisponible.", failure);
            return lastPacket == 0 || Stopwatch.GetElapsedTime(lastPacket).TotalMilliseconds > 200 ? default : bands.Levels;
        }
    }

    private void Process(ReadOnlySpan<byte> data)
    {
        lock (gate)
        {
            for (int offset = 0; offset + frameSize <= data.Length; offset += frameSize)
            {
                for (int channel = 0; channel < frame.Length; channel++)
                {
                    var sample = data[(offset + channel * bytesPerSample)..];
                    frame[channel] = bytesPerSample switch
                    {
                        2 => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768f,
                        3 => ((sample[0] << 8) | (sample[1] << 16) | (sample[2] << 24)) / 2147483648f,
                        _ when floating => BinaryPrimitives.ReadSingleLittleEndian(sample),
                        _ => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f,
                    };
                }
                bands.AddFrame(frame);
            }
            if (!data.IsEmpty) lastPacket = Stopwatch.GetTimestamp();
        }
    }

    public void Dispose() => capture.Dispose();
}

internal sealed class ScreenSampler : IDisposable
{
    private readonly Bitmap thumbnail = new(48, 27);
    private Bitmap? desktop;

    public PaletteColor Color(PaletteColor previous)
    {
        var bounds = Screen.PrimaryScreen?.Bounds ?? throw new IOException("Écran principal indisponible.");
        if (desktop?.Size != bounds.Size)
        {
            var replacement = new Bitmap(bounds.Width, bounds.Height);
            desktop?.Dispose();
            desktop = replacement;
        }
        using (var graphics = Graphics.FromImage(desktop))
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        using (var graphics = Graphics.FromImage(thumbnail))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            graphics.DrawImage(desktop, 0, 0, thumbnail.Width, thumbnail.Height);
        }
        Span<Rgb> pixels = stackalloc Rgb[48 * 27];
        for (int y = 0; y < thumbnail.Height; y++)
        for (int x = 0; x < thumbnail.Width; x++)
        {
            var pixel = thumbnail.GetPixel(x, y);
            pixels[y * thumbnail.Width + x] = new(pixel.R, pixel.G, pixel.B);
        }
        return Effects.ScreenColor(pixels, previous);
    }

    public void Dispose()
    {
        desktop?.Dispose();
        thumbnail.Dispose();
    }
}
