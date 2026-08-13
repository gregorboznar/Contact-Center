namespace ContactCenter.Configuration;

public sealed class YeastarOptions
{
    public const string SectionName = "Yeastar";

    public string Host { get; set; } = string.Empty;

    public string SmsApiUsername { get; set; } = string.Empty;

    public string SmsApiPassword { get; set; } = string.Empty;

    public int SmsPort { get; set; } = 1;

    public int SmsTcpApiPort { get; set; } = 5038;

    public bool SmsQueueEnabled { get; set; } = true;

    public int SmsSendIntervalSeconds { get; set; } = 10;

    public int SmsFinalStatusTimeoutSeconds { get; set; } = 60;

    public string SmsSendMode { get; set; } = "TcpWithStatus";
}
