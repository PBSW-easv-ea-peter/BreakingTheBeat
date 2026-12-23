using MongoDB.Bson;
using MongoDB.Driver;
using Serilog;

namespace QualityService.Setup;

// MongoDB: review data and audit log.
public static class MongoSetup
{
    public static IServiceCollection AddMongo(this IServiceCollection services, IConfiguration configuration)
    {
        string connectionString = configuration.GetConnectionString("QualityMongo")
            ?? throw new InvalidOperationException("ConnectionStrings:QualityMongo is not configured.");

        string databaseName = configuration["Mongo:Database"]
            ?? throw new InvalidOperationException("Mongo:Database is not configured.");

        // Class maps must be registered before the first serialization.
        MusicQualityControl.Infrastructure.Mongo.MongoMapping.Register();

        // Singleton: MongoClient is thread-safe and owns the connection pool; one per application.
        services.AddSingleton<IMongoClient>(new MongoClient(connectionString));
        services.AddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(databaseName));

        return services;
    }

    // Runs after Build(): needs the finished service provider.
    public static async Task CheckMongoConnectionAsync(this WebApplication app)
    {
        IMongoDatabase database = app.Services.GetRequiredService<IMongoDatabase>();
        string databaseName = database.DatabaseNamespace.DatabaseName;

        try
        {
            await database.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));
            await MusicQualityControl.Infrastructure.Mongo.MongoMapping.EnsureIndexesAsync(database);
            Log.Information("MongoDB connected: {Database}", databaseName);
        }
        catch (Exception ex)
        {
            // Log only: Postgres still serves the existing endpoints until #15 moves them to MongoDB.
            Log.Warning(ex, "MongoDB not reachable: {Database}", databaseName);
        }
    }
}
