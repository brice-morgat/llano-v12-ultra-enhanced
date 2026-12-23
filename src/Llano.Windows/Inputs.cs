using System.Buffers.Binary;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace LlanoEnhanced;

internal sealed record AudioOutput(string Id, string Name)
{
    public override string ToString() => Name;

    internal static IReadOnlyList<AudioOutput> Available()
    {
        using var enumerator = new MMDeviceEnumerator();
        var outputs = new List<AudioOutput> { new("", "Sortie Windows par défaut") };
        foreach (var endpoint in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (endpoint) outputs.Add(new(endpoint.ID, endpoint.FriendlyName));
        }
        return outputs;
    }

    internal static MMDevice Open(string id)
    {
        using var enumerator = new MMDeviceEnumerator();
        return id.Length == 0 ? enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : enumerator.GetDevice(id);
    }
}

internal sealed class PlaybackAudio : IDisposable
{
    private readonly WasapiLoopbackCapture capture;
    private readonly MMDevice endpoint;
    private readonly object gate = new();
    private readonly AudioBands bands;
    private readonly float[] frame;
    private readonly int bytesPerSample;
    private readonly int frameSize;
    private readonly bool floating;
    private Exception? failure;

    public PlaybackAudio(string outputId)
    {
        endpoint = AudioOutput.Open(outputId);
        try
        {
            capture = new WasapiLoopbackCapture(endpoint);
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
            capture?.Dispose();
            endpoint.Dispose();
            throw;
        }
    }

    public AudioLevels Levels()
    {
        lock (gate)
        {
            if (failure is not null) throw new IOException("La capture de la sortie audio est indisponible.", failure);
            return bands.TakePeaks();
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
        }
    }

    public void Dispose()
    {
        try { capture.Dispose(); }
        finally { endpoint.Dispose(); }
    }
}

internal sealed class ScreenSampler : IDisposable
{
    private readonly Bitmap thumbnail = new(48, 27);
    private Bitmap? desktop;

    public (PaletteColor Color, bool Dark) Sample(PaletteColor previous)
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
        int dark = 0;
        for (int y = 0; y < thumbnail.Height; y++)
        for (int x = 0; x < thumbnail.Width; x++)
        {
            var pixel = thumbnail.GetPixel(x, y);
            pixels[y * thumbnail.Width + x] = new(pixel.R, pixel.G, pixel.B);
            if (Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) < 24) dark++;
        }
        return (Effects.ScreenColor(pixels, previous), dark >= pixels.Length * 0.94);
    }

    public void Dispose()
    {
        desktop?.Dispose();
        thumbnail.Dispose();
    }
}
