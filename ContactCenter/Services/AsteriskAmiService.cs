using System.Net.Sockets;
using System.Text;
using ContactCenter.Configuration;
using Microsoft.Extensions.Options;

namespace ContactCenter.Services;

public class AsteriskAmiService : IAsteriskAmiService
{
  private readonly PbxOptions _options;
  private readonly ILogger<AsteriskAmiService> _logger;

  public AsteriskAmiService(
      IOptions<PbxOptions> options,
      ILogger<AsteriskAmiService> logger)
  {
    _options = options.Value;
    _logger = logger;
  }

  public async Task<AmiOriginateResult> OriginateCallAsync(
      Guid callId,
      string agentExtension,
      string dialedNumber,
      CancellationToken cancellationToken = default)
  {
    var actionId = $"call-{callId}";

    try
    {
      using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

      using var client = new TcpClient();

      await client.ConnectAsync(
          _options.AmiHost,
          _options.AmiPort,
          timeoutCts.Token
      );

      await using var stream = client.GetStream();

      using var reader = new StreamReader(
          stream,
          Encoding.ASCII,
          detectEncodingFromByteOrderMarks: false,
          bufferSize: 1024,
          leaveOpen: true
      );

      await using var writer = new StreamWriter(
          stream,
          Encoding.ASCII,
          bufferSize: 1024,
          leaveOpen: true
      )
      {
        NewLine = "\r\n",
        AutoFlush = true
      };

      // Read AMI banner: "Asterisk Call Manager/..."
      var banner = await reader.ReadLineAsync(timeoutCts.Token);
      _logger.LogInformation("AMI banner: {Banner}", banner);

      await SendAmiActionAsync(writer, new Dictionary<string, string>
      {
        ["Action"] = "Login",
        ["Username"] = _options.AmiUsername,
        ["Secret"] = _options.AmiPassword
      }, timeoutCts.Token);

      var loginResponse = await ReadAmiMessageAsync(reader, timeoutCts.Token);

      if (!IsSuccess(loginResponse))
      {
        _logger.LogWarning("AMI login failed: {Response}", loginResponse);

        return new AmiOriginateResult(
            false,
            actionId,
            loginResponse,
            "AMI login failed"
        );
      }

      await SendAmiActionAsync(writer, new Dictionary<string, string>
      {
        ["Action"] = "Originate",
        ["ActionID"] = actionId,

        // First call the agent softphone.
        ["Channel"] = $"PJSIP/{agentExtension}",

        // When agent answers, Asterisk continues here.
        ["Context"] = _options.OriginateContext,

        // Example: 9040123456
        ["Exten"] = dialedNumber,

        ["Priority"] = _options.OriginatePriority.ToString(),
        ["CallerID"] = agentExtension,
        ["Timeout"] = _options.OriginateTimeoutMs.ToString(),
        ["Async"] = "true",

        ["Variable"] = $"CONTACTCENTER_CALL_ID={callId}"
      }, timeoutCts.Token);

      var originateResponse = await ReadAmiMessageAsync(reader, timeoutCts.Token);

      await SendAmiActionAsync(writer, new Dictionary<string, string>
      {
        ["Action"] = "Logoff"
      }, timeoutCts.Token);

      var success = IsSuccess(originateResponse);

      return new AmiOriginateResult(
          success,
          actionId,
          originateResponse,
          success ? null : "AMI Originate failed"
      );
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "AMI Originate failed for call {CallId}", callId);

      return new AmiOriginateResult(
          false,
          actionId,
          ex.ToString(),
          ex.Message
      );
    }
  }

  private static async Task SendAmiActionAsync(
      StreamWriter writer,
      Dictionary<string, string> fields,
      CancellationToken cancellationToken)
  {
    foreach (var field in fields)
    {
      await writer.WriteLineAsync($"{field.Key}: {field.Value}");
    }

    await writer.WriteLineAsync();
    await writer.FlushAsync(cancellationToken);
  }

  private static async Task<string> ReadAmiMessageAsync(
      StreamReader reader,
      CancellationToken cancellationToken)
  {
    var response = new StringBuilder();

    while (!cancellationToken.IsCancellationRequested)
    {
      var line = await reader.ReadLineAsync(cancellationToken);

      if (line is null)
      {
        break;
      }

      if (line.Length == 0)
      {
        if (response.Length > 0)
        {
          break;
        }

        continue;
      }

      response.AppendLine(line);
    }

    return response.ToString();
  }

  private static bool IsSuccess(string amiResponse)
  {
    return amiResponse.Contains(
        "Response: Success",
        StringComparison.OrdinalIgnoreCase
    );
  }
}