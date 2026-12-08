using System.Security.Claims;
using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MusicCatalog.Features.Label.Create;
using MusicCatalogContext.Features;
using MusicCatalogContext.Features.Contributor;
using MusicCatalogContext.Features.ContributorRole;
using MusicCatalogContext.Features.Countries.Get;
using MusicCatalogContext.Features.Genre.Interfaces;
using MusicCatalogContext.Features.Language.Interfaces;
using MusicCatalogContext.Features.MusicRelease;
using MusicCatalogContext.Features.MusicRelease.Create;
using MusicCatalogContext.Features.Track;
using MusicCatalogContext.Infrastructure;
using MusicCatalogContext.Infrastructure.Repositories;
using MusicCatalogContext.Infrastructure.UnitOfWorks;
using MusicCatalogContext.Shared.Interfaces;
using MusicCatalogService.Infrastructure.Auth;
using MusicCatalogService.Logging.Behaviors;
using MusicCatalogService.Logging.Middleware;
using Serilog;
using Serilog.Enrichers.Span;

namespace MusicCatalogService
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

            var musicCatalogConnectionString = builder.Configuration.GetConnectionString("MusicCatalogDb");

            // Postgres role per request (SET ROLE)
            builder.Services.AddScoped<PostgresRoleService>();
            builder.Services.AddScoped<PostgresRoleInterceptor>();

            // DbContext
            builder.Services.AddDbContext<MusicCatalogDbContext>((sp, options) =>
            {
                var interceptor = sp.GetRequiredService<PostgresRoleInterceptor>();

                var connectionString =
                    builder.Configuration.GetConnectionString("MusicCatalogDb")
                    ?? throw new InvalidOperationException(
                        "Connection string 'MusicCatalogDb' not found.");

                options.UseNpgsql(connectionString);
                options.AddInterceptors(interceptor);
            });

            // Authentication: validerer JWT udstedt af user-management-service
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
            // CQRS: query-handlerne læser i dag via write-modellens repositories (fx IReleaseRepository).
            // Det er det midlertidige valg, indtil read-siden er besluttet (se docs/ApiGateway_plan.md).
            builder.Services.AddScoped<ILanguageRepository, LanguageRepository>();
            builder.Services.AddScoped<ICountryRepository, CountryRepository>();
            builder.Services.AddScoped<IGenreRepository, GenreRepository>();
            builder.Services.AddScoped<ITrackRepository, TrackRepository>();
            builder.Services.AddScoped<IContributorRepository, ContributorRepository>();
            builder.Services.AddScoped<IContributorRoleRepository, ContributionRoleRepository>();
            builder.Services.AddScoped<IReleaseRepository, ReleaseRepository>();
            builder.Services.AddScoped<IOutBoxRepository, OutboxRepository>();
            builder.Services.AddScoped<IUnitOfWork, MusicCatalogUnitOfWork>();
            builder.Services.AddScoped<ILabelRepository, LabelRepository>();

            // MediatR: alle handlers ligger i modulets assembly
            builder.Services.AddMediatR(cfg =>
                cfg.RegisterServicesFromAssembly(typeof(CreateReleaseCommand).Assembly));

            builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
            builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExceptionHandlingBehavior<,>));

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

            app.UseMiddleware<UserEnrichmentMiddleware>();

            app.MapControllers();

            Log.Information("Application started in {Environment}", app.Environment.EnvironmentName);

            if (musicCatalogConnectionString is null)
            {
                Log.Warning("MusicCatalog connection string not loaded");
            }
            else
            {
                Log.Information(
                    "MusicCatalog connection loaded: {ConnectionString}",
                    SanitizeConnectionString(musicCatalogConnectionString));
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
