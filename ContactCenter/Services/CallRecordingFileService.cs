namespace ContactCenter.Services;

public enum RecordingFileStatus
{
    Found,
    InvalidFileName,
    Missing
}

public sealed record RecordingFileResult(
    RecordingFileStatus Status,
    Stream? Stream = null);

public interface ICallRecordingFileService
{
    RecordingFileResult OpenRead(string? recordingFileName);
}

public sealed class CallRecordingFileService : ICallRecordingFileService
{
    public const string RecordingBaseDirectory =
        "/var/spool/asterisk/monitor/contactcenter";

    private readonly string _baseDirectory;

    public CallRecordingFileService()
        : this(RecordingBaseDirectory)
    {
    }

    internal CallRecordingFileService(string baseDirectory)
    {
        _baseDirectory = Path.GetFullPath(baseDirectory);
    }

    public RecordingFileResult OpenRead(string? recordingFileName)
    {
        if (!IsSafeRecordingFileName(recordingFileName))
        {
            return new RecordingFileResult(RecordingFileStatus.InvalidFileName);
        }

        var fullPath = Path.GetFullPath(Path.Combine(_baseDirectory, recordingFileName!));
        var basePrefix = _baseDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? _baseDirectory
            : $"{_baseDirectory}{Path.DirectorySeparatorChar}";

        if (!fullPath.StartsWith(basePrefix, StringComparison.Ordinal))
        {
            return new RecordingFileResult(RecordingFileStatus.InvalidFileName);
        }

        try
        {
            if ((File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
            {
                return new RecordingFileResult(RecordingFileStatus.InvalidFileName);
            }

            var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite,
                bufferSize: 64 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            return new RecordingFileResult(RecordingFileStatus.Found, stream);
        }
        catch (FileNotFoundException)
        {
            return new RecordingFileResult(RecordingFileStatus.Missing);
        }
        catch (DirectoryNotFoundException)
        {
            return new RecordingFileResult(RecordingFileStatus.Missing);
        }
        catch (UnauthorizedAccessException)
        {
            return new RecordingFileResult(RecordingFileStatus.Missing);
        }
    }

    public static bool IsSafeRecordingFileName(string? recordingFileName)
    {
        if (string.IsNullOrWhiteSpace(recordingFileName) ||
            !string.Equals(
                Path.GetExtension(recordingFileName),
                ".wav",
                StringComparison.OrdinalIgnoreCase) ||
            recordingFileName is "." or ".." ||
            recordingFileName.IndexOfAny(['/', '\\']) >= 0 ||
            recordingFileName.Any(char.IsControl))
        {
            return false;
        }

        return string.Equals(
            recordingFileName,
            Path.GetFileName(recordingFileName),
            StringComparison.Ordinal);
    }
}
