namespace QualityService.Infrastructure.Auth
{
    // Maps the caller to the Postgres group role used for the MusicQualityControl database.
    // Only the roles that have grants in 04_MusicQualityControl.sql are mapped.
    public class PostgresRoleService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public PostgresRoleService(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public Task<string> GetDatabaseRole()
        {
            var httpContext = _httpContextAccessor.HttpContext;

            if (httpContext is null)
            {
                return Task.FromResult("app_background_worker");
            }

            // Worker requests: the controller validates the key itself
            if (httpContext.Request.Headers.TryGetValue("X-Worker-Key", out var workerKey)
                && !string.IsNullOrEmpty(workerKey))
            {
                return Task.FromResult("app_background_worker");
            }

            var user = httpContext.User;

            if (user.Identity?.IsAuthenticated != true)
            {
                return Task.FromResult("app_anon");
            }

            if (user.IsInRole("Admin"))
            {
                return Task.FromResult("app_admin");
            }

            if (user.IsInRole("Quality controller"))
            {
                return Task.FromResult("app_quality_controller");
            }

            return Task.FromResult("app_anon");
        }
    }
}
