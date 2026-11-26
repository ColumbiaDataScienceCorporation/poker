FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore Services/Payment/PokerPlatform.Payment.API/PokerPlatform.Payment.API.csproj
RUN dotnet publish Services/Payment/PokerPlatform.Payment.API/PokerPlatform.Payment.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "PokerPlatform.Payment.API.dll"]
