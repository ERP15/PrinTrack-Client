using System.Security.Claims;
using System.Text.Json;
using PrintTrack.Models;

namespace PrintTrack.Services
{
    public static class AuditLogHelper
    {
        private const int MaxActionLength = 255;
        private const int MaxReasonLength = 255;
        private const int MaxUsernameLength = 100;
        private const int MaxEntityTypeLength = 60;
        private const int MaxEntityIdLength = 64;
        private const int MaxValuesLength = 2000;

        public static AuditLog CreateEntry(
            ClaimsPrincipal? actor,
            string action,
            string entityType,
            string? entityId = null,
            string? reason = null,
            object? beforeValues = null,
            object? afterValues = null,
            DateTime? timestamp = null,
            int? explicitUserId = null,
            string? explicitUsername = null)
        {
            var userId = explicitUserId ?? TryParseUserId(actor);
            var username = !string.IsNullOrWhiteSpace(explicitUsername)
                ? explicitUsername.Trim()
                : actor?.Identity?.Name?.Trim();

            if (string.IsNullOrWhiteSpace(username))
            {
                username = userId.HasValue ? $"User #{userId.Value}" : "System";
            }

            return new AuditLog
            {
                UserId = userId,
                Username = Truncate(username, MaxUsernameLength),
                Action = Truncate(action?.Trim() ?? string.Empty, MaxActionLength),
                EntityType = Truncate(entityType?.Trim() ?? string.Empty, MaxEntityTypeLength),
                EntityId = string.IsNullOrWhiteSpace(entityId) ? null : Truncate(entityId.Trim(), MaxEntityIdLength),
                Reason = string.IsNullOrWhiteSpace(reason) ? null : Truncate(reason.Trim(), MaxReasonLength),
                BeforeValues = SerializeValues(beforeValues),
                AfterValues = SerializeValues(afterValues),
                DateTime = timestamp ?? DateTime.Now
            };
        }

        public static int? TryParseUserId(ClaimsPrincipal? user)
        {
            var raw = user?.FindFirst("UserId")?.Value;
            return int.TryParse(raw, out var id) ? id : null;
        }

        private static string? SerializeValues(object? values)
        {
            if (values == null)
            {
                return null;
            }

            var serialized = values is string text
                ? text.Trim()
                : JsonSerializer.Serialize(values);

            if (string.IsNullOrWhiteSpace(serialized))
            {
                return null;
            }

            return Truncate(serialized, MaxValuesLength);
        }

        private static string Truncate(string value, int maxLength)
        {
            return value.Length <= maxLength ? value : value.Substring(0, maxLength);
        }
    }
}
