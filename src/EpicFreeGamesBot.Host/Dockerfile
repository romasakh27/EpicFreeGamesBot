# Сборка из корня репозитория:
#   docker build -f src/EpicFreeGamesBot.Host/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
# Коммит сборки: попадает в версию приложения («1.0.0+abcdef1» в статусе бота). CI передаёт github.sha.
ARG SOURCE_REVISION=
WORKDIR /repo

# Сначала только файлы, влияющие на restore, — чтобы кэшировать слой с пакетами.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/EpicFreeGamesBot.Domain/EpicFreeGamesBot.Domain.csproj src/EpicFreeGamesBot.Domain/
COPY src/EpicFreeGamesBot.Application/EpicFreeGamesBot.Application.csproj src/EpicFreeGamesBot.Application/
COPY src/EpicFreeGamesBot.Infrastructure/EpicFreeGamesBot.Infrastructure.csproj src/EpicFreeGamesBot.Infrastructure/
COPY src/EpicFreeGamesBot.Host/EpicFreeGamesBot.Host.csproj src/EpicFreeGamesBot.Host/
RUN dotnet restore src/EpicFreeGamesBot.Host/EpicFreeGamesBot.Host.csproj

COPY src/ src/
RUN dotnet publish src/EpicFreeGamesBot.Host/EpicFreeGamesBot.Host.csproj \
    -c $BUILD_CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false \
    /p:SourceRevisionId=$SOURCE_REVISION

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

# Каталог логов (том в compose) должен быть доступен непривилегированному пользователю образа.
RUN mkdir -p /app/logs && chown "$APP_UID" /app/logs
USER $APP_UID

EXPOSE 8080
ENTRYPOINT ["dotnet", "EpicFreeGamesBot.Host.dll"]
