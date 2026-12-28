using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ILogger = Serilog.ILogger;

namespace Gateway.Logging.Middleware
{
    public class ExceptionHandlingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger _logger;

        public ExceptionHandlingMiddleware(
            RequestDelegate next,
            ILogger logger)
        {
            _next = next;
            _logger = logger.ForContext<ExceptionHandlingMiddleware>();
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                var (statusCode, message) = Map(ex);

                var log = _logger
                    .ForContext("Path", context.Request.Path)
                    .ForContext("StatusCode", statusCode);

                if (statusCode >= StatusCodes.Status500InternalServerError)
                    log.Error(ex, "Unhandled exception");
                else
                    log.Warning(ex, "Request failed with {StatusCode}", statusCode);

                // Er svaret allerede begyndt at blive sendt, kan statuskoden ikke ændres.
                if (context.Response.HasStarted)
                    throw;

                context.Response.Clear();
                context.Response.StatusCode = statusCode;
                context.Response.ContentType = "application/json";

                var json = JsonSerializer.Serialize(new { Message = message });
                await context.Response.WriteAsync(json);
            }
        }

        // Klientfejl (4xx) får exceptionens besked med. Ved 500 skjules detaljerne.
        public static (int StatusCode, string Message) Map(Exception ex) => ex switch
        {
            ValidationException v => (StatusCodes.Status400BadRequest,
                string.Join("; ", v.Errors.Select(e => e.ErrorMessage))),
            ArgumentException => (StatusCodes.Status400BadRequest, ex.Message),
            KeyNotFoundException => (StatusCodes.Status404NotFound, ex.Message),
            InvalidOperationException => (StatusCodes.Status409Conflict, ex.Message),
            // Concurrency token conflict (xmin on Release): someone else saved in between (ADR 0004).
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict,
                "The data was changed by someone else. Reload and try again."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.")
        };
    }
}
