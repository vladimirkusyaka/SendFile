using System.Security.Cryptography;
using System.Text;

namespace SendFile.Classes.Services
{
    public sealed class BasicAuthValidator
    {
        private readonly IConfiguration _configuration;

        public BasicAuthValidator(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public bool IsAuthorized(HttpContext context)
        {
            var authHeader = context.Request.Headers.Authorization.ToString();

            if (string.IsNullOrWhiteSpace(authHeader) ||
                !authHeader.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var encoded = authHeader["Basic ".Length..].Trim();

            string decoded;
            try
            {
                decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
            }
            catch
            {
                return false;
            }

            var separatorIndex = decoded.IndexOf(':');
            if (separatorIndex <= 0)
                return false;

            var username = decoded[..separatorIndex];
            var password = decoded[(separatorIndex + 1)..];

            var expectedUsername = _configuration["Server:Username"] ?? string.Empty;
            var expectedPassword = _configuration["Server:Password"] ?? string.Empty;

            return FixedEquals(username, expectedUsername) && FixedEquals(password, expectedPassword);
        }

        private static bool FixedEquals(string left, string right)
        {
            var leftBytes = Encoding.UTF8.GetBytes(left);
            var rightBytes = Encoding.UTF8.GetBytes(right);
            return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
        }
    }
}
