using McpGateway.Host.Models;

namespace McpGateway.Host.Services;

public class ApiKeyStore
{
    public ApiKeyStore(IConfiguration configuration)
    {
        Keys = configuration.GetSection(ApiKeyOptionsSectionName).Get<List<ApiKeyEntry>>() ?? [];
    }

    public const string ApiKeyOptionsSectionName = "ApiKeys";

    public IReadOnlyList<ApiKeyEntry> Keys { get; }

    public bool AuthenticationEnabled => Keys.Count > 0;

    public ApiKeyEntry? Find(string providedKey)
    {
        foreach (var entry in Keys)
        {
            if (entry.Key.Length != providedKey.Length)
                continue;

            if (System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.UTF8.GetBytes(entry.Key),
                    System.Text.Encoding.UTF8.GetBytes(providedKey)))
            {
                return entry;
            }
        }

        return null;
    }
}
