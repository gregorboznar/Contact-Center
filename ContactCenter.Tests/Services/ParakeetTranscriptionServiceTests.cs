using ContactCenter.Configuration;
using ContactCenter.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ContactCenter.Tests.Services;

public sealed class ParakeetTranscriptionServiceTests : IDisposable
{
    private readonly string _temporaryDirectory = Path.Combine(
        Path.GetTempPath(),
        $"contact-center-transcription-{Guid.NewGuid():N}");

    public ParakeetTranscriptionServiceTests()
    {
        Directory.CreateDirectory(_temporaryDirectory);
    }

    [Theory]
    [InlineData("../secret.wav")]
    [InlineData("subdirectory/call.wav")]
    [InlineData("/tmp/call.wav")]
    public async Task TranscribeAsync_UnsafeFileName_ReturnsFailed(string fileName)
    {
        using var service = CreateService("unused.sh");

        var result = await service.TranscribeAsync(fileName, CancellationToken.None);

        Assert.Equal(ParakeetTranscriptionOutcome.Failed, result.Outcome);
        Assert.Contains("invalid", result.ErrorMessage!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TranscribeAsync_MissingFile_ReturnsFailed()
    {
        using var service = CreateService("unused.sh");

        var result = await service.TranscribeAsync("missing.wav", CancellationToken.None);

        Assert.Equal(ParakeetTranscriptionOutcome.Failed, result.Outcome);
        Assert.Contains("does not exist", result.ErrorMessage!);
    }

    [Fact]
    public async Task TranscribeAsync_FileBelowMinimumSize_ReturnsNoAudio()
    {
        await File.WriteAllBytesAsync(
            Path.Combine(_temporaryDirectory, "tiny.wav"),
            new byte[999]);
        using var service = CreateService("unused.sh");

        var result = await service.TranscribeAsync("tiny.wav", CancellationToken.None);

        Assert.Equal(ParakeetTranscriptionOutcome.NoAudio, result.Outcome);
    }

    [Fact]
    public async Task TranscribeAsync_ValidJson_ReturnsCompletedResult()
    {
        await File.WriteAllBytesAsync(
            Path.Combine(_temporaryDirectory, "call.wav"),
            new byte[1000]);
        var scriptPath = Path.Combine(_temporaryDirectory, "success.sh");
        await File.WriteAllTextAsync(
            scriptPath,
            "printf '%s' '{\"text\":\"Test transcript\",\"elapsedSeconds\":0.12,\"sampleRate\":8000}'\n");
        using var service = CreateService(scriptPath);

        var result = await service.TranscribeAsync("call.wav", CancellationToken.None);

        Assert.Equal(ParakeetTranscriptionOutcome.Completed, result.Outcome);
        Assert.Equal("Test transcript", result.Text);
        Assert.Equal(0.12, result.ProviderElapsedSeconds);
        Assert.Equal(8000, result.SampleRate);
    }

    [Fact]
    public async Task TranscribeAsync_NonzeroExit_ReturnsSanitizedFailure()
    {
        await File.WriteAllBytesAsync(
            Path.Combine(_temporaryDirectory, "call.wav"),
            new byte[1000]);
        var scriptPath = Path.Combine(_temporaryDirectory, "failure.sh");
        await File.WriteAllTextAsync(
            scriptPath,
            "printf 'model failed\\nwith details' >&2\nexit 3\n");
        using var service = CreateService(scriptPath);

        var result = await service.TranscribeAsync("call.wav", CancellationToken.None);

        Assert.Equal(ParakeetTranscriptionOutcome.Failed, result.Outcome);
        Assert.Equal("model failed with details", result.ErrorMessage);
    }

    [Fact]
    public async Task TranscribeAsync_InvalidJson_ReturnsFailed()
    {
        await File.WriteAllBytesAsync(
            Path.Combine(_temporaryDirectory, "call.wav"),
            new byte[1000]);
        var scriptPath = Path.Combine(_temporaryDirectory, "invalid.sh");
        await File.WriteAllTextAsync(scriptPath, "printf 'not-json'\n");
        using var service = CreateService(scriptPath);

        var result = await service.TranscribeAsync("call.wav", CancellationToken.None);

        Assert.Equal(ParakeetTranscriptionOutcome.Failed, result.Outcome);
        Assert.Contains("invalid output", result.ErrorMessage!);
    }

    [Fact]
    public void SanitizeError_RemovesLineBreaksAndTruncates()
    {
        var result = ParakeetTranscriptionService.SanitizeError(
            $"first\nsecond\t{new string('x', 2100)}");

        Assert.DoesNotContain('\n', result);
        Assert.DoesNotContain('\t', result);
        Assert.Equal(2000, result.Length);
    }

    private ParakeetTranscriptionService CreateService(string scriptPath)
    {
        var options = Options.Create(new TranscriptionOptions
        {
            PythonPath = "/bin/sh",
            ScriptPath = scriptPath,
            RecordingDirectory = _temporaryDirectory,
            TimeoutMinutes = 1
        });

        return new ParakeetTranscriptionService(
            options,
            NullLogger<ParakeetTranscriptionService>.Instance);
    }

    public void Dispose()
    {
        Directory.Delete(_temporaryDirectory, recursive: true);
        GC.SuppressFinalize(this);
    }
}
