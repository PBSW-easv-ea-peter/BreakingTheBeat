using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Gateway.Logging.Middleware;
using Microsoft.AspNetCore.Http;
using Serilog;

namespace Gateway.Tests.Gateway;

public class ExceptionHandlingMiddlewareTests
{
    private static async Task<(int Status, string Message)> Invoke(Exception toThrow)
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw toThrow,
            new LoggerConfiguration().CreateLogger());

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(ctx);

        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        return (ctx.Response.StatusCode, doc.RootElement.GetProperty("Message").GetString()!);
    }

    [Fact]
    public async Task ValidationException_gives_400_with_errors()
    {
        var ex = new ValidationException(new[] { new ValidationFailure("Name", "Name is required.") });

        var (status, message) = await Invoke(ex);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
        Assert.Contains("Name is required.", message);
    }

    [Fact]
    public async Task ArgumentException_gives_400()
    {
        var (status, _) = await Invoke(new ArgumentException("Title is required."));
        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    [Fact]
    public async Task KeyNotFoundException_gives_404()
    {
        var (status, message) = await Invoke(new KeyNotFoundException("Podcast with ID 7 not found."));
        Assert.Equal(StatusCodes.Status404NotFound, status);
        Assert.Equal("Podcast with ID 7 not found.", message);
    }

    [Fact]
    public async Task InvalidOperationException_gives_409()
    {
        var (status, _) = await Invoke(new InvalidOperationException("Release can no longer be updated."));
        Assert.Equal(StatusCodes.Status409Conflict, status);
    }

    [Fact]
    public async Task DbUpdateConcurrencyException_gives_409()
    {
        // An xmin conflict in an HTTP handler (ADR 0004) must not give 500.
        (int status, _) = await Invoke(new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException("xmin changed"));
        Assert.Equal(StatusCodes.Status409Conflict, status);
    }

    [Fact]
    public async Task Unexpected_exception_gives_500_and_hides_details()
    {
        var (status, message) = await Invoke(new Exception("connection string with password"));

        Assert.Equal(StatusCodes.Status500InternalServerError, status);
        Assert.DoesNotContain("password", message);
    }
}
