using ContactCenter.Configuration;
using Microsoft.Extensions.Options;

namespace ContactCenter.Services;

public sealed class YeastarSmsService(
    HttpClient httpClient,
    IOptions<YeastarOptions> options,
    ILogger<YeastarSmsService> logger) : IYeastarSmsService
{
    private readonly YeastarOptions _options = options.Value;

    public async Task<YeastarSmsResult> SendSmsAsync(
        string phoneNumber,
        string message,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetConfiguration(out var host, out var configurationError))
        {
            return new YeastarSmsResult(
                false,
                null,
                configurationError,
                IsConfigurationError: true
            );
        }

        var url = $"http://{host}/cgi/WebCGI?1500101=account={Uri.EscapeDataString(_options.SmsApiUsername.Trim())}" +
                  $"&password={Uri.EscapeDataString(_options.SmsApiPassword)}" +
                  $"&port={_options.SmsPort}" +
                  $"&destination={Uri.EscapeDataString(phoneNumber)}" +
                  $"&content={Uri.EscapeDataString(message)}";

        logger.LogInformation(
            "Sending TG100 SMS via HTTP. Host: {Host}, SMS port: {SmsPort}, Phone number: {PhoneNumber}, Message length: {MessageLength}",
            host,
            _options.SmsPort,
            phoneNumber,
            message.Length
        );


        try
        {
            using var response = await httpClient.GetAsync(url, cancellationToken);
            var providerResponse = await response.Content.ReadAsStringAsync(cancellationToken);

            logger.LogInformation(
                "TG100 SMS HTTP response. Status code: {StatusCode}, Body: {ProviderResponse}",
                (int)response.StatusCode,
                providerResponse
            );

            var success = providerResponse.Contains(
                "Response: Success",
                StringComparison.OrdinalIgnoreCase
            );

            if (success)
            {
                return new YeastarSmsResult(true, providerResponse, null);
            }

            var providerReportedError = providerResponse.Contains(
                "Response: Error",
                StringComparison.OrdinalIgnoreCase
            );
            var errorMessage = response.IsSuccessStatusCode
                ? providerReportedError
                    ? $"TG100 rejected the SMS: {providerResponse.Trim()}"
                    : "TG100 did not confirm that the SMS was queued."
                : $"TG100 returned HTTP {(int)response.StatusCode} without a success response.";

            return new YeastarSmsResult(false, providerResponse, errorMessage);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "TG100 SMS request timed out. Exception: {ExceptionType}, Message: {ExceptionMessage}",
                exception.GetType().Name,
                GetSafeExceptionMessage(exception, url)
            );
            return new YeastarSmsResult(false, null, "TG100 SMS request timed out.");
        }
        catch (OperationCanceledException exception)
        {
            logger.LogWarning(
                "TG100 SMS request was cancelled. Exception: {ExceptionType}, Message: {ExceptionMessage}",
                exception.GetType().Name,
                GetSafeExceptionMessage(exception, url)
            );
            return new YeastarSmsResult(false, null, "TG100 SMS request was cancelled.");
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(
                "TG100 SMS request failed. Exception: {ExceptionType}, Message: {ExceptionMessage}",
                exception.GetType().Name,
                GetSafeExceptionMessage(exception, url)
            );
            return new YeastarSmsResult(false, null, "Could not reach the TG100 SMS API.");
        }
        catch (Exception exception)
        {
            logger.LogError(
                "TG100 SMS request failed unexpectedly. Exception: {ExceptionType}, Message: {ExceptionMessage}",
                exception.GetType().Name,
                GetSafeExceptionMessage(exception, url)
            );
            return new YeastarSmsResult(
                false,
                null,
                "An unexpected TG100 SMS API error occurred."
            );
        }
    }

    private bool TryGetConfiguration(out string host, out string errorMessage)
    {
        host = _options.Host.Trim().TrimEnd('/');

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(_options.SmsApiUsername) ||
            string.IsNullOrWhiteSpace(_options.SmsApiPassword) ||
            _options.SmsPort <= 0)
        {
            errorMessage = "Yeastar SMS API configuration is incomplete.";
            return false;
        }

        if (!Uri.TryCreate($"http://{host}/", UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttp ||
            uri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            errorMessage = "Yeastar SMS API host configuration is invalid.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    private string GetSafeExceptionMessage(Exception exception, string requestUrl)
    {
        var message = exception.Message.Replace(
            requestUrl,
            "[redacted TG100 request URL]",
            StringComparison.Ordinal
        );

        if (!string.IsNullOrEmpty(_options.SmsApiPassword))
        {
            message = message.Replace(
                _options.SmsApiPassword,
                "[redacted]",
                StringComparison.Ordinal
            );
        }

        return message;
    }
}
