namespace ContactCenter.Services;

public sealed class AmiMessage
{
    private readonly IReadOnlyDictionary<string, string> _fields;

    public AmiMessage(IEnumerable<KeyValuePair<string, string>> fields)
    {
        _fields = new Dictionary<string, string>(fields, StringComparer.OrdinalIgnoreCase);
    }

    public string? this[string name] =>
        _fields.TryGetValue(name, out var value) ? value : null;

    public string? EventName => this["Event"];

    public static async Task<AmiMessage?> ReadAsync(
        TextReader reader,
        CancellationToken cancellationToken = default)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);

            if (line is null)
            {
                return fields.Count == 0 ? null : new AmiMessage(fields);
            }

            if (line.Length == 0)
            {
                if (fields.Count > 0)
                {
                    return new AmiMessage(fields);
                }

                continue;
            }

            var separatorIndex = line.IndexOf(':');

            if (separatorIndex <= 0)
            {
                continue;
            }

            var name = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].TrimStart();

            if (name.Length > 0)
            {
                fields[name] = value;
            }
        }

        return null;
    }
}
