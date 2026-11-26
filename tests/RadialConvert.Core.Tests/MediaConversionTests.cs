using System.Diagnostics;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Conversion.Converters;
using RadialConvert.Core.Settings;
using Xunit;

namespace RadialConvert.Core.Tests;

public class MediaConversionTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"rc_media_test_{Guid.NewGuid():N}");
    private readonly ConversionService _service = new();
    private readonly AppSettings _settings = new();

    public MediaConversionTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    private string CreateSampleWav(string name)
    {
        var path = Path.Combine(_tempDir, name);
        const int sampleRate = 22050;
        const int numSamples = sampleRate / 2; // 0.5 sec
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);

        bw.Write("RIFF"u8);
        bw.Write(36 + numSamples * 2);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(numSamples * 2);
        for (var i = 0; i < numSamples; i++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * 440.0 * i / sampleRate) * 12000);
            bw.Write(sample);
        }
        return path;
    }

    private string? CreateSampleMp4(string name)
    {
        var ffmpeg = MediaConverter.FindFfmpegPath();
        if (ffmpeg is null) return null;

        var path = Path.Combine(_tempDir, name);
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var a in new[] { "-y", "-f", "lavfi", "-i", "testsrc=duration=0.6:size=160x120:rate=15", "-f", "lavfi", "-i", "sine=frequency=440:duration=0.6", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", path })
        {
            psi.ArgumentList.Add(a);
        }
        using var proc = Process.Start(psi)!;
        proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        return proc.ExitCode == 0 && File.Exists(path) ? path : null;
    }

    [Theory]
    [InlineData(ActionIds.AudToMp3, ".mp3")]
    [InlineData(ActionIds.AudToOgg, ".ogg")]
    [InlineData(ActionIds.AudToFlac, ".flac")]
    public async Task WavAudio_ConvertsToTargetAudioFormats(string actionId, string expectedExt)
    {
        if (MediaConverter.FindFfmpegPath() is null) return;

        var wav = CreateSampleWav("tone.wav");
        var res = await _service.ConvertAsync(new(actionId, expectedExt, expectedExt, expectedExt, "", "audio"), [wav], _settings);

        Assert.True(res.Success, res.ErrorMessage);
        var outPath = Assert.Single(res.OutputPaths);
        Assert.True(File.Exists(outPath));
        Assert.Equal(expectedExt, Path.GetExtension(outPath), ignoreCase: true);
        Assert.True(new FileInfo(outPath).Length > 500);
    }

    [Fact]
    public async Task Mp4Video_ConvertsToGifMkvMp3AndCompress()
    {
        var mp4 = CreateSampleMp4("clip.mp4");
        if (mp4 is null) return;

        var gifRes = await _service.ConvertAsync(new(ActionIds.VidToGif, "GIF", "GIF", ".gif", "", "video"), [mp4], _settings);
        Assert.True(gifRes.Success, gifRes.ErrorMessage);
        Assert.Equal("GIF89a", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(gifRes.PrimaryOutputPath!).Take(6).ToArray()));

        var mkvRes = await _service.ConvertAsync(new(ActionIds.VidToMkv, "MKV", "MKV", ".mkv", "", "video"), [mp4], _settings);
        Assert.True(mkvRes.Success, mkvRes.ErrorMessage);
        Assert.True(new FileInfo(mkvRes.PrimaryOutputPath!).Length > 1000);

        var mp3Res = await _service.ConvertAsync(new(ActionIds.AudToMp3, "MP3", "MP3", ".mp3", "", "audio"), [mp4], _settings);
        Assert.True(mp3Res.Success, mp3Res.ErrorMessage);
        Assert.True(new FileInfo(mp3Res.PrimaryOutputPath!).Length > 500);

        var compRes = await _service.ConvertAsync(new(ActionIds.VidCompress, "Сжать", "Сжать", ".mp4", "", "compress"), [mp4], _settings);
        Assert.True(compRes.Success, compRes.ErrorMessage);
        Assert.EndsWith("_compressed.mp4", compRes.PrimaryOutputPath!, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
