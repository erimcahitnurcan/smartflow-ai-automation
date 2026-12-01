using System.Security.Cryptography;
using System.Text;

namespace SmartFlow.Api.Endpoints;

/// <summary>
/// Allows a request only if the X-Api-Key header matches the key stored under the given configuration key.
/// Separate keys for writing and reading follow least privilege: the key stored in n8n can only write.
/// Fails closed: when no key is configured, every request is rejected.
/// </summary>
public sealed class ApiKeyEndpointFilter(string configurationKey) : IEndpointFilter
{
    public const string HeaderName = "X-Api-Key";
    public const string WriteKeyConfiguration = "SmartFlow:ApiKey";
    public const string ReadKeyConfiguration = "SmartFlow:ReadApiKey";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var configuration = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        var expectedKey = configuration[configurationKey];
        var providedKey = context.HttpContext.Request.Headers[HeaderName].ToString();

        if (string.IsNullOrEmpty(expectedKey) || !KeysMatch(expectedKey, providedKey))
        {
            return TypedResults.Unauthorized();
        }

        return await next(context);
    }

    // Constant-time comparison, so response timing does not reveal how much of the key was correct.
    private static bool KeysMatch(string expected, string provided) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(provided));
}
