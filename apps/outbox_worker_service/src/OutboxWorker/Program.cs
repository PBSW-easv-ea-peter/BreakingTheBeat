using OutboxWorker.Setup;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddOutboxDatabase(builder.Configuration)
    .AddQcApiClient(builder.Configuration)
    .AddOutboxProcessing(builder.Configuration);

IHost host = builder.Build();
host.Run();
