using ContactCenter.Services;
using Xunit;

namespace ContactCenter.Tests.Services;

public sealed class CallRecordingFileServiceTests : IDisposable
{
    private readonly string _temporaryDirectory = Path.Combine(
        Path.GetTempPath(),
        $"contact-center-recordings-{Guid.NewGuid():N}");

    public CallRecordingFileServiceTests()
    {
        Directory.CreateDirectory(_temporaryDirectory);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../secret.wav")]
    [InlineData("subdirectory/call.wav")]
    [InlineData("call.mp3")]
    public void OpenRead_RejectsInvalidFileNames(string? fileName)
    {
        var service = new CallRecordingFileService(_temporaryDirectory);

        var result = service.OpenRead(fileName);

        Assert.Equal(RecordingFileStatus.InvalidFileName, result.Status);
        Assert.Null(result.Stream);
    }

    [Fact]
    public void OpenRead_MissingSafeFile_ReturnsMissing()
    {
        var service = new CallRecordingFileService(_temporaryDirectory);

        var result = service.OpenRead("1787084629.36.wav");

        Assert.Equal(RecordingFileStatus.Missing, result.Status);
    }

    [Fact]
    public async Task OpenRead_ExistingWav_ReturnsReadableStream()
    {
        var path = Path.Combine(_temporaryDirectory, "1787084629.36.wav");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4]);
        var service = new CallRecordingFileService(_temporaryDirectory);

        var result = service.OpenRead("1787084629.36.wav");

        Assert.Equal(RecordingFileStatus.Found, result.Status);
        Assert.NotNull(result.Stream);
        await using var stream = result.Stream;
        Assert.Equal(4, stream.Length);
    }

    public void Dispose()
    {
        Directory.Delete(_temporaryDirectory, recursive: true);
        GC.SuppressFinalize(this);
    }
}
