using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Application.Admin;
using EpicFreeGamesBot.Application.Excel;
using EpicFreeGamesBot.Application.MiniApp;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Domain.Giveaways;
using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;
using EpicFreeGamesBot.Infrastructure.Epic;
using EpicFreeGamesBot.Infrastructure.Excel;
using EpicFreeGamesBot.Infrastructure.Persistence;
using EpicFreeGamesBot.Infrastructure.Scheduling;
using EpicFreeGamesBot.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Quartz;
using Telegram.Bot;

namespace EpicFreeGamesBot.Infrastructure;

public static class DependencyInjection
{
    public const string PostgresConnectionStringName = "Postgres";

    /// <summary>Выключатель фоновых задач (Quartz). В интеграционных тестах — <c>false</c>.</summary>
    public const string SchedulerEnabledKey = "Scheduler:Enabled";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        AddPersistence(services, configuration);
        AddEpic(services);
        AddTelegram(services, configuration);

        if (configuration.GetValue(SchedulerEnabledKey, defaultValue: true))
        {
            AddScheduling(services);
        }
        else
        {
            services.AddSingleton<IEpicCheckScheduler, DisabledEpicCheckScheduler>();
        }

        return services;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();

    private static void AddPersistence(IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(PostgresConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{PostgresConnectionStringName}' is not configured. " +
                $"Set the ConnectionStrings__{PostgresConnectionStringName} environment variable.");
        }

        services.AddDbContext<AppDbContext>(options => ConfigureDbContext(options, connectionString));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IGameRepository, GameRepository>();
        services.AddScoped<IGiveawayRepository, GiveawayRepository>();
        services.AddScoped<IBotSettingsRepository, BotSettingsRepository>();
        services.AddScoped<IGiveawayDeliveryLog, GiveawayDeliveryLog>();
        services.AddScoped<IEpicCheckLog, EpicCheckLog>();
        services.AddScoped<IMiniAppQueries, MiniAppQueries>();
        services.AddScoped<IAdminQueries, AdminQueries>();
        services.AddSingleton<IExcelService, ClosedXmlExcelService>();

        services.AddSingleton<DatabaseReadiness>();
        services.AddHostedService<DatabaseInitializer>();

        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("postgres", tags: [HealthTags.Ready]);
    }

    private static void AddEpic(IServiceCollection services) =>
        services.AddHttpClient<IEpicGamesClient, EpicGamesClient>(client =>
        {
            client.BaseAddress = EpicGamesClient.BaseAddress;
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EpicFreeGamesBot/1.0");
        });

    private static void AddTelegram(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<TelegramOptions>(configuration.GetSection(TelegramOptions.SectionName));
        services.Configure<MiniAppOptions>(configuration.GetSection(MiniAppOptions.SectionName));

        var options = configuration.GetSection(TelegramOptions.SectionName).Get<TelegramOptions>() ?? new TelegramOptions();
        if (!options.IsConfigured)
        {
            services.AddScoped<IBotMessenger, DisabledBotMessenger>();
            services.AddHostedService<TelegramDisabledNotice>();
            return;
        }

        services.AddHttpClient(nameof(TelegramBotClient))
            .AddTypedClient<ITelegramBotClient>(httpClient => new TelegramBotClient(options.BotToken!, httpClient));
        services.AddScoped<IBotMessenger, TelegramBotMessenger>();
        services.AddSingleton<TelegramUpdateHandler>();
        services.AddHostedService<TelegramPollingService>();
    }

    private static void AddScheduling(IServiceCollection services)
    {
        services.AddQuartz(quartz =>
        {
            quartz.AddJob<EpicCheckJob>(job => job.WithIdentity(EpicCheckJob.Key).StoreDurably());
            quartz.AddJob<CleanupJob>(job => job.WithIdentity(CleanupJob.Key).StoreDurably());
        });
        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        services.AddSingleton<QuartzEpicCheckScheduler>();
        services.AddSingleton<IEpicCheckScheduler>(provider => provider.GetRequiredService<QuartzEpicCheckScheduler>());
        services.AddHostedService<JobScheduler>();
    }

    /// <summary>Предупреждение в логе при старте без токена бота.</summary>
    private sealed class TelegramDisabledNotice(ILogger<TelegramDisabledNotice> logger) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            logger.LogWarning(
                "Telegram bot token is not configured (Telegram:BotToken): the bot is disabled, messages are not sent");
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
