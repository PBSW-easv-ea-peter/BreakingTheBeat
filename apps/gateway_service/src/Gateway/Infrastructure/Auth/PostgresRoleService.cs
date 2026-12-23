namespace Gateway.Infrastructure.Auth
{

    public class PostgresRoleService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public PostgresRoleService(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public Task<string> GetDatabaseRole()
        {
            // Set explicitly by code without an HTTP request, e.g. the QC event consumer (#20).
            if (DatabaseRoleOverride.Current is { } overriddenRole)
            {
                return Task.FromResult(overriddenRole);
            }

            var user = _httpContextAccessor.HttpContext?.User;

            // Ingen request eller ingen gyldig JWT: mindst privilegerede rolle (fail-closed).
            // Gateway har intet baggrundsarbejde; det ligger i OutboxWorker.
            if(user?.Identity?.IsAuthenticated != true)
            {
                return Task.FromResult("app_anon");
            }

            if (user.IsInRole("Admin"))
            {
                return Task.FromResult("app_admin");
            }

            if (user.IsInRole("Content creator"))
            {
                return Task.FromResult("app_content_creator");
            }

            if (user.IsInRole("Quality controller"))
            {
                return Task.FromResult("app_quality_controller");
            }

            return Task.FromResult("app_anon");
        }
    }
}

