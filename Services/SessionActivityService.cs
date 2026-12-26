using Microsoft.Extensions.Caching.Memory;

namespace PrintTrack.Services
{
    public sealed class SessionActivityService
    {
        public const int TimeoutSeconds = 1200;
        private const string CacheKeyPrefix = "auth-session-activity:";
        private readonly IMemoryCache _cache;

        public SessionActivityService(IMemoryCache cache)
        {
            _cache = cache;
        }

        public string StartSession()
        {
            var sessionId = Guid.NewGuid().ToString("N");
            Touch(sessionId);
            return sessionId;
        }

        public bool IsActive(string? sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId) ||
                !_cache.TryGetValue<DateTimeOffset>(GetCacheKey(sessionId), out var lastActivity))
            {
                return false;
            }

            if (DateTimeOffset.UtcNow - lastActivity >= TimeSpan.FromSeconds(TimeoutSeconds))
            {
                Remove(sessionId);
                return false;
            }

            return true;
        }

        public void Touch(string sessionId)
        {
            _cache.Set(
                GetCacheKey(sessionId),
                DateTimeOffset.UtcNow,
                TimeSpan.FromSeconds(TimeoutSeconds));
        }

        public void Remove(string? sessionId)
        {
            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                _cache.Remove(GetCacheKey(sessionId));
            }
        }

        private static string GetCacheKey(string sessionId) => $"{CacheKeyPrefix}{sessionId}";
    }
}
