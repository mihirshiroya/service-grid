using Npgsql;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders().AddJsonConsole();
var connection = builder.Configuration.GetConnectionString("ServiceGrid")
    ?? throw new InvalidOperationException("Missing ServiceGrid connection");
if (!builder.Environment.IsDevelopment()) TransportPolicy.ValidateDatabase(connection);
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection));
builder.Services.AddHostedService<Worker.ProbeWorker>();
builder.Services.AddHostedService<Worker.CompanyWorker>();
await builder.Build().RunAsync();
