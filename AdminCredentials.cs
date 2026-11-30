using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Kim;

public sealed class AdminCredentials(string? password)
{
    private const string VersionClaim = "admin-password-version";
    private readonly byte[]? _passwordHash = string.IsNullOrWhiteSpace(password)
        ? null
        : SHA256.HashData(Encoding.UTF8.GetBytes(password));

    public bool IsConfigured => _passwordHash is not null;

    public ClaimsPrincipal? SignIn(string? suppliedPassword)
    {
        if (_passwordHash is null || suppliedPassword is null ||
            !CryptographicOperations.FixedTimeEquals(
                _passwordHash, SHA256.HashData(Encoding.UTF8.GetBytes(suppliedPassword))))
        {
            return null;
        }

        return new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "Admin"), new Claim(VersionClaim, Convert.ToHexString(_passwordHash))],
            CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public bool IsCurrent(ClaimsPrincipal? principal) =>
        _passwordHash is not null && principal?.FindFirstValue(VersionClaim) == Convert.ToHexString(_passwordHash);
}
