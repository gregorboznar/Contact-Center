namespace ContactCenter.Configuration;

public sealed class TranscriptionOptions
{
    public const string SectionName = "Transcription";

    public bool Enabled { get; set; }

    public string PythonPath { get; set; } = "/opt/parakeet/venv/bin/python";

    public string ScriptPath { get; set; } = "/opt/parakeet/transcribe.py";

    public string RecordingDirectory { get; set; } =
        "/var/spool/asterisk/monitor/contactcenter";

    public int PollIntervalSeconds { get; set; } = 5;

    public int TimeoutMinutes { get; set; } = 30;
}
