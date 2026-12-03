using EpicFreeGamesBot.Application;
using EpicFreeGamesBot.Application.Bot.Commands;
using EpicFreeGamesBot.Host.MiniApp;
using EpicFreeGamesBot.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Serilog;

const string LogTemplate =
    "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

// Логгер на время старта: ловит ошибки до построения хоста. Затем его заменяет AddSerilog.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddSerilog((services, logger) =>
    {
        logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .WriteTo.Console(outputTemplate: LogTemplate);

        // Файл с ротацией (DESIGN.md §10). В тестах не пишем, чтобы не мусорить на диске.
        if (!builder.Environment.IsEnvironment("Testing"))
        {
            logger.WriteTo.File(
                "logs/app-.log",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                outputTemplate: LogTemplate);
        }
    });

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddMiniApp(builder.Configuration);

    // Команды бота: один экземпляр обработчиков на апдейт (scope создаёт TelegramUpdateHandler).
    builder.Services.AddMediator(options =>
    {
        options.ServiceLifetime = ServiceLifetime.Scoped;
        options.Assemblies = [typeof(StartCommand)];
    });

    var app = builder.Build();

    app.UseSerilogRequestLogging();

    // Mini App: CORS до аутентификации, чтобы preflight-запросы браузера не требовали initData.
    app.UseCors();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapMiniAppApi();
    app.MapAdminApi();

    // live — процесс жив; ready — готов работать (доступна БД).
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains(HealthTags.Ready),
    });

    app.Run();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
    return 1;
}
finally
{
    Log.CloseAndFlush();
}
