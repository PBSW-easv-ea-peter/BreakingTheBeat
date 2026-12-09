namespace OutboxWorker.Setup;

public static class HttpClientSetup
{
    public static IServiceCollection AddQcApiClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient("QcApi", client =>
        {
            string? baseUrl = configuration["QcApi:BaseUrl"];
            string? workerKey = configuration["WorkerAuth:Key"];

            client.BaseAddress = new Uri(baseUrl!);
            client.DefaultRequestHeaders.Add("X-Worker-Key", workerKey);
        });

        return services;
    }
}
