FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["EpicFreeGamesBot.API/EpicFreeGamesBot.API.csproj", "EpicFreeGamesBot.API/"]
RUN dotnet restore "EpicFreeGamesBot.API/EpicFreeGamesBot.API.csproj"
COPY . .
WORKDIR "/src/EpicFreeGamesBot.API"
RUN dotnet build "./EpicFreeGamesBot.API.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./EpicFreeGamesBot.API.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "EpicFreeGamesBot.API.dll"]
