FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore Services/GameEngine/PokerPlatform.GameEngine.API/PokerPlatform.GameEngine.API.csproj
RUN dotnet publish Services/GameEngine/PokerPlatform.GameEngine.API/PokerPlatform.GameEngine.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "PokerPlatform.GameEngine.API.dll"]
