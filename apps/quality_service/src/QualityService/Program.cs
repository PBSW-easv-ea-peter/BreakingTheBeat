using System.Security.Claims;
using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MusicQualityControl.Features;
using MusicQualityControl.Features.SubmitReleaseToQc;
using MusicQualityControl.Infrastructure;
using QualityService.Infrastructure.Auth;
using QualityService.Logging.Behaviors;
using QualityService.Logging.Middleware;
using QualityService.Setup;
using Serilog;
using Serilog.Enrichers.Span;
using MongoDB.Bson;
using MongoDB.Driver;

namespace QualityService
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddHttpContextAccessor();

            // Serilog
#pragma warning disable CA1305
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
                .MinimumLevel.Override("System", Serilog.Events.LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .Enrich.WithProcessId()
                .Enrich.WithThreadId()
                .Enrich.WithSpan()
                .WriteTo.Console()
                .CreateLogger();
#pragma warning restore CA1305

            builder.Host.UseSerilog();
            builder.Services.AddSingleton(Log.Logger);

            var musicQualityControlConnectionString = builder.Configuration.GetConnectionString("MusicQualityControlDb");

            // Postgres role per request (SET ROLE)
            builder.Services.AddScoped<PostgresRoleService>();
            builder.Services.AddScoped<PostgresRoleInterceptor>();

            // DbContext
            builder.Services.AddDbContext<MusicQualityControlDbContext>((sp, options) =>
            {
                var interceptor = sp.GetRequiredService<PostgresRoleInterceptor>();

                var connectionString =
                    builder.Configuration.GetConnectionString("MusicQualityControlDb")
                    ?? throw new InvalidOperationException(
                        "Connection string 'MusicQualityControlDb' not found.");

                options.UseNpgsql(connectionString);
                options.AddInterceptors(interceptor);
            });

            // MongoDB: review data and audit log.
            // Singleton: MongoClient is thread-safe and owns the connection pool; one per application.
            var mongoConnectionString =
                builder.Configuration.GetConnectionString("QualityMongo")
                ?? throw new InvalidOperationException("Connection string 'QualityMongo' not found.");

            var mongoDatabaseName =
                builder.Configuration["Mongo:Database"]
                ?? throw new InvalidOperationException("Setting 'Mongo:Database' not found.");

            MusicQualityControl.Infrastructure.Mongo.MongoMapping.Register();
            builder.Services.AddSingleton<IMongoClient>(new MongoClient(mongoConnectionString));
            builder.Services.AddSingleton(sp =>
                sp.GetRequiredService<IMongoClient>().GetDatabase(mongoDatabaseName));

            // Authentication: validates JWTs issued by the Gateway
            builder.Services.AddAuthentication("Bearer")
                .AddJwtBearer("Bearer", options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,

                        ValidIssuer = builder.Configuration["Jwt:Issuer"],
                        ValidAudience = builder.Configuration["Jwt:Audience"],
                        IssuerSigningKey = new SymmetricSecurityKey(
                            Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),

                        RoleClaimType = ClaimTypes.Role,
                        NameClaimType = ClaimTypes.Name
                    };
                });

            builder.Services.AddAuthorization();

            // Repositories
            builder.Services.AddScoped<IReleaseQcQueueItemRepository, ReleaseQcQueueItemRepository>();
            builder.Services.AddScoped<MusicQualityControl.Features.Reviews.IReleaseReviewRepository, MusicQualityControl.Infrastructure.Mongo.MongoReleaseReviewRepository>();

            // MediatR
            builder.Services.AddMediatR(cfg =>
                cfg.RegisterServicesFromAssembly(typeof(SubmitReleaseToQcCommand).Assembly));

            builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
            builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExceptionHandlingBehavior<,>));

            // Messaging
            builder.Services.AddMessaging(builder.Configuration);

            builder.Services.AddControllers();
            builder.Services.AddOpenApi();

            var app = builder.Build();

            app.UseSerilogRequestLogging();

            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
            }

            app.UseMiddleware<ExceptionHandlingMiddleware>();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();

            Log.Information("Application started in {Environment}", app.Environment.EnvironmentName);

            if (musicQualityControlConnectionString is null)
            {
                Log.Warning("MusicQualityControl connection string not loaded");
            }
            else
            {
                Log.Information(
                    "MusicQualityControl connection loaded: {ConnectionString}",
                    SanitizeConnectionString(musicQualityControlConnectionString));
            }

            try
            {
                var mongoDb = app.Services.GetRequiredService<IMongoDatabase>();
                await mongoDb.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));
                await MusicQualityControl.Infrastructure.Mongo.MongoMapping.EnsureIndexesAsync(mongoDb);
                Log.Information("MongoDB connected: {Database}", mongoDatabaseName);
            }
            catch (Exception ex)
            {
                // Log only: Postgres still serves the existing endpoints until #15 moves them to MongoDB.
                Log.Warning(ex, "MongoDB not reachable: {Database}", mongoDatabaseName);
            }

            try
            {
                Log.Information("Starting web application");

                await app.RunAsync();
            }
            catch (Exception ex)
            {
                Log.Fatal(ex, "Application terminated unexpectedly");
            }
            finally
            {
                await Log.CloseAndFlushAsync();
            }
        }

        private static string SanitizeConnectionString(string connectionString)
        {
            var parts = connectionString.Split(';');

            for (var i = 0; i < parts.Length; i++)
            {
                if (parts[i].StartsWith("Password=", StringComparison.OrdinalIgnoreCase))
                {
                    parts[i] = "Password=****";
                }
            }

            return string.Join(';', parts);
        }
    }
}
