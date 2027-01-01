FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Restore in its own layer, so code changes do not download the packages again.
COPY global.json ./
COPY src/SupportAssistant/SupportAssistant.csproj src/SupportAssistant/
RUN dotnet restore src/SupportAssistant/SupportAssistant.csproj

COPY demo-veri/ demo-veri/
COPY src/ src/
RUN dotnet publish src/SupportAssistant/SupportAssistant.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Non-root user that the base image provides.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "SupportAssistant.dll"]
