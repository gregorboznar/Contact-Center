using System.Diagnostics;
using System.Text.Json;
using ContactCenter.Configuration;
using ContactCenter.Models;
using Microsoft.Extensions.Options;

namespace ContactCenter.Services;

public enum ParakeetTranscriptionOutcome
{
    Completed,
    NoAudio,
    Failed
}

public sealed record ParakeetTranscriptionResult(
    ParakeetTranscriptionOutcome Outcome,
    string? Text = null,
    string? ErrorMessage = null,
    double? ProviderElapsedSeconds = null,
    int? SampleRate = null);

public interface IParakeetTranscriptionService
{
    Task<ParakeetTranscriptionResult> TranscribeAsync(
        string recordingFileName,
        CancellationToken cancellationToken);
}

public sealed class ParakeetTranscriptionService(
    IOptions<TranscriptionOptions> options,
    ILogger<ParakeetTranscriptionService> logger) : IParakeetTranscriptionService, IDisposable
{
    private const int MinimumRecordingBytes = 1000;
    private const int MaximumErrorLength = 2000;
    private readonly TranscriptionOptions _options = options.Value;
    private readonly SemaphoreSlim _processGate = new(1, 1);

    public async Task<ParakeetTranscriptionResult> TranscribeAsync(
        string recordingFileName,
        CancellationToken cancellationToken)
    {
        var recordingPathResult = ResolveRecordingPath(recordingFileName);

        if (recordingPathResult.ErrorMessage is not null)
        {
            return Failed(recordingPathResult.ErrorMessage);
        }

        var recordingPath = recordingPathResult.Path!;
        FileInfo recording;

        try
        {
            recording = new FileInfo(recordingPath);

            if (!recording.Exists)
            {
                return Failed("The recording file does not exist.");
            }

            if ((recording.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return Failed("The recording file path is not allowed.");
            }

            if (recording.Length < MinimumRecordingBytes)
            {
                return new ParakeetTranscriptionResult(ParakeetTranscriptionOutcome.NoAudio);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Failed("The recording file is unavailable.");
        }

        await _processGate.WaitAsync(cancellationToken);

        try
        {
            return await RunProcessAsync(recordingPath, recordingFileName, cancellationToken);
        }
        finally
        {
            _processGate.Release();
        }
    }

    internal (string? Path, string? ErrorMessage) ResolveRecordingPath(string recordingFileName)
    {
        if (string.IsNullOrWhiteSpace(recordingFileName) ||
            recordingFileName.Any(char.IsControl) ||
            !string.Equals(
                Path.GetFileName(recordingFileName),
                recordingFileName,
                StringComparison.Ordinal))
        {
            return (null, "The recording file name is invalid.");
        }

        try
        {
            var baseDirectory = Path.GetFullPath(_options.RecordingDirectory);
            var recordingPath = Path.GetFullPath(Path.Combine(baseDirectory, recordingFileName));
            var basePrefix = baseDirectory.EndsWith(Path.DirectorySeparatorChar)
                ? baseDirectory
                : $"{baseDirectory}{Path.DirectorySeparatorChar}";

            if (!recordingPath.StartsWith(basePrefix, StringComparison.Ordinal))
            {
                return (null, "The recording file path is not allowed.");
            }

            return (recordingPath, null);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return (null, "The recording file path is invalid.");
        }
    }

    private async Task<ParakeetTranscriptionResult> RunProcessAsync(
        string recordingPath,
        string safeRecordingFileName,
        CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = _options.PythonPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        process.StartInfo.ArgumentList.Add(_options.ScriptPath);
        process.StartInfo.ArgumentList.Add(recordingPath);

        var stopwatch = Stopwatch.StartNew();

        try
        {
            if (!process.Start())
            {
                return Failed("The transcription process could not be started.");
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            logger.LogError(
                exception,
                "Failed to start Parakeet transcription process for {RecordingFileName}.",
                safeRecordingFileName);
            return Failed("The transcription process could not be started.");
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeoutCancellation = new CancellationTokenSource(
            TimeSpan.FromMinutes(Math.Max(1, _options.TimeoutMinutes)));
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutCancellation.Token);

        try
        {
            await process.WaitForExitAsync(linkedCancellation.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            KillProcess(process);
            await WaitForOutputAsync(stdoutTask, stderrTask);
            logger.LogWarning(
                "Parakeet transcription timed out after {DurationSeconds:F2} seconds for {RecordingFileName}.",
                stopwatch.Elapsed.TotalSeconds,
                safeRecordingFileName);
            return Failed($"Transcription timed out after {_options.TimeoutMinutes} minutes.");
        }
        catch (OperationCanceledException)
        {
            KillProcess(process);
            await WaitForOutputAsync(stdoutTask, stderrTask);
            throw;
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        stopwatch.Stop();

        if (process.ExitCode != 0)
        {
            logger.LogWarning(
                "Parakeet transcription failed. RecordingFileName: {RecordingFileName}, ExitCode: {ExitCode}, DurationSeconds: {DurationSeconds:F2}",
                safeRecordingFileName,
                process.ExitCode,
                stopwatch.Elapsed.TotalSeconds);
            return Failed(string.IsNullOrWhiteSpace(stderr)
                ? $"Transcription process exited with code {process.ExitCode}."
                : stderr);
        }

        try
        {
            var output = JsonSerializer.Deserialize<ParakeetJsonOutput>(
                stdout,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (output is null || string.IsNullOrWhiteSpace(output.Text))
            {
                return Failed("The transcription process returned no transcript text.");
            }

            logger.LogInformation(
                "Parakeet transcription completed. RecordingFileName: {RecordingFileName}, DurationSeconds: {DurationSeconds:F2}, ProviderElapsedSeconds: {ProviderElapsedSeconds}, SampleRate: {SampleRate}",
                safeRecordingFileName,
                stopwatch.Elapsed.TotalSeconds,
                output.ElapsedSeconds,
                output.SampleRate);

            return new ParakeetTranscriptionResult(
                ParakeetTranscriptionOutcome.Completed,
                output.Text.Trim(),
                ProviderElapsedSeconds: output.ElapsedSeconds,
                SampleRate: output.SampleRate);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(
                exception,
                "Parakeet returned invalid JSON for {RecordingFileName} after {DurationSeconds:F2} seconds.",
                safeRecordingFileName,
                stopwatch.Elapsed.TotalSeconds);
            return Failed("The transcription process returned invalid output.");
        }
    }

    private static async Task WaitForOutputAsync(Task<string> stdoutTask, Task<string> stderrTask)
    {
        try
        {
            await Task.WhenAll(stdoutTask, stderrTask);
        }
        catch (Exception)
        {
            // The process streams can close abruptly after the process tree is killed.
        }
    }

    private static void KillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static ParakeetTranscriptionResult Failed(string errorMessage) =>
        new(
            ParakeetTranscriptionOutcome.Failed,
            ErrorMessage: SanitizeError(errorMessage));

    internal static string SanitizeError(string errorMessage)
    {
        var sanitized = string.Join(
            ' ',
            errorMessage.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries))
            .Trim();

        if (string.IsNullOrEmpty(sanitized))
        {
            return "Transcription failed.";
        }

        return sanitized.Length <= MaximumErrorLength
            ? sanitized
            : sanitized[..MaximumErrorLength];
    }

    public void Dispose() => _processGate.Dispose();

    private sealed record ParakeetJsonOutput(
        string? Text,
        double? ElapsedSeconds,
        int? SampleRate);
}
