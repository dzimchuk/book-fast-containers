using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace BookFast.Web.Common.Authentication;

public interface IUserTokenStore
{
    Task<UserTokens> FindAsync(string sessionId, CancellationToken cancellationToken = default);
    Task SaveAsync(string sessionId, UserTokens tokens, CancellationToken cancellationToken = default);
    Task RemoveAsync(string sessionId, CancellationToken cancellationToken = default);
}

internal sealed class DistributedUserTokenStore(
    IDistributedCache cache,
    IDataProtectionProvider dataProtection,
    TimeSpan entryLifetime,
    ILogger<DistributedUserTokenStore> logger) : IUserTokenStore
{
    private const string KeyPrefix = "bf:tokens:";

    // Keep the protection purpose stable across the assembly/namespace move so existing sessions remain readable.
    private readonly IDataProtector protector = dataProtection.CreateProtector("BookFast.Web.Authentication.UserTokens");

    public async Task<UserTokens> FindAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var entry = await cache.GetAsync(KeyPrefix + sessionId, cancellationToken);
        if (entry is null)
        {
            return null;
        }

        byte[] plaintext;
        try
        {
            plaintext = protector.Unprotect(entry);
        }
        catch (CryptographicException)
        {
            logger.LogWarning("A session's tokens could not be decrypted; the user has to sign in again.");
            return null;
        }

        var tokens = JsonSerializer.Deserialize<UserTokens>(plaintext);
        if (tokens is null || string.IsNullOrWhiteSpace(tokens.AccessToken) || tokens.AccessTokenExpiresAt == default)
        {
            throw new InvalidDataException("A stored session does not contain valid token data.");
        }

        return tokens;
    }

    public Task SaveAsync(string sessionId, UserTokens tokens, CancellationToken cancellationToken = default) =>
        cache.SetAsync(KeyPrefix + sessionId, protector.Protect(JsonSerializer.SerializeToUtf8Bytes(tokens)),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = entryLifetime }, cancellationToken);

    public Task RemoveAsync(string sessionId, CancellationToken cancellationToken = default) =>
        cache.RemoveAsync(KeyPrefix + sessionId, cancellationToken);
}
