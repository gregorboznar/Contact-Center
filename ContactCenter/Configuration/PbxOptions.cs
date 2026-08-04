namespace ContactCenter.Configuration;

public class PbxOptions
{
    public string AmiHost { get; set; } = "127.0.0.1";
    public int AmiPort { get; set; } = 5038;
    public string AmiUsername { get; set; } = string.Empty;
    public string AmiPassword { get; set; } = string.Empty;

    public string OriginateContext { get; set; } = "internal";
    public int OriginatePriority { get; set; } = 1;
    public int OriginateTimeoutMs { get; set; } = 30000;
}
