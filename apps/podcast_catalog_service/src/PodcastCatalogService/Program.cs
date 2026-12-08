using System.Security.Claims;
using System.Text;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PodcastCatalog.Domain.Entities;
using PodcastCatalog.Features.Contributors;
using PodcastCatalog.Features.Podcasts.Interfaces;
using PodcastCatalog.Features.Podcasts.PodcastCore.Create;
using PodcastCatalog.Infrastructure;
using PodcastCatalog.Infrastructure.Repositories;
using PodcastCatalog.Shared.Interfaces;
using PodcastCatalogService.Infrastructure.Auth;
using PodcastCatalogService.Logging.Behaviors;
using PodcastCatalogService.Logging.Middleware;
using Serilog;
using Serilog.Enrichers.Span;

namespace PodcastCatalogService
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

            var podcastCatalogConnectionString = builder.Configuration.GetConnectionString("PodcastCatalogDb");

            // Postgres role per request (SET ROLE)
            builder.Services.AddScoped<PostgresRoleService>();
            builder.Services.AddScoped<PostgresRoleInterceptor>();

            // DbContext
            builder.Services.AddDbContext<PodcastCatalogDbContext>((sp, options) =>
            {
                var interceptor = sp.GetRequiredService<PostgresRoleInterceptor>();

                var connectionString =
                    builder.Configuration.GetConnectionString("PodcastCatalogDb")
                    ?? throw new InvalidOperationException(
                        "Connection string 'PodcastCatalogDb' not found.");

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
            builder.Services.AddScoped<IPodcastRepository, PodcastRepository>();
            builder.Services.AddScoped<IContributorRepository, ContributorRepository>();
            builder.Services.AddScoped<ICrudRepository<Language>, LanguageRepository>();
            builder.Services.AddScoped<IReadRepository<Category>, CategoryRepository>();
            builder.Services.AddScoped<IReadRepository<ContributorRole>, ContributorRoleRepository>();
            builder.Services.AddScoped<ICrudRepository<Contributor>, ContributorRepository>();

            // Validators: alle ligger i modulets assembly
            builder.Services.AddValidatorsFromAssemblyContaining<CreatePodcastValidator>();

            // MediatR
            builder.Services.AddMediatR(cfg =>
                cfg.RegisterServicesFromAssembly(typeof(CreatePodcastHandler).Assembly));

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

            if (podcastCatalogConnectionString is null)
            {
                Log.Warning("PodcastCatalog connection string not loaded");
            }
            else
            {
                Log.Information(
                    "PodcastCatalog connection loaded: {ConnectionString}",
                    SanitizeConnectionString(podcastCatalogConnectionString));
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
