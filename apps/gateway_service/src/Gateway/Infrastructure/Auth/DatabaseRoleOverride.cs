namespace Gateway.Infrastructure.Auth
{
    // Lets code that runs without an HTTP request (a message consumer) choose its database role
    // explicitly, instead of getting the fallback in PostgresRoleService.
    // AsyncLocal flows with the async call, so the role only applies inside the using-block.
    public static class DatabaseRoleOverride
    {
        public const string QcEventConsumer = "app_qc_event_consumer";

        private static readonly AsyncLocal<string?> _current = new();

        public static string? Current => _current.Value;

        public static IDisposable Use(string role)
        {
            var previous = _current.Value;
            _current.Value = role;
            return new Restore(previous);
        }

        private sealed class Restore : IDisposable
        {
            private readonly string? _previous;
            public Restore(string? previous) => _previous = previous;
            public void Dispose() => _current.Value = _previous;
        }
    }
}
