# Multi-stage build for catalog-api. Build from the REPOSITORY ROOT:
#   docker build -t catalog-api:v1 -f Services/Catalog/Catalog.Api/Dockerfile .

# Stage 1: build. The SDK image (~800 MB) only compiles.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
# Only the .csproj files first: "dotnet restore" becomes its own layer and stays cached
# until a project file changes, so editing code does not download the NuGet packages again.
COPY ["Services/Catalog/Catalog.Api/Catalog.Api.csproj", "Services/Catalog/Catalog.Api/"]
COPY ["Platform.ServiceDefaults/Platform.ServiceDefaults.csproj", "Platform.ServiceDefaults/"]
COPY ["Platform.EventBus/Platform.EventBus.csproj", "Platform.EventBus/"]
RUN dotnet restore "Services/Catalog/Catalog.Api/Catalog.Api.csproj"
# Then the source code (bin/ and obj/ are excluded by .dockerignore).
COPY ["Services/Catalog/Catalog.Api/", "Services/Catalog/Catalog.Api/"]
COPY ["Platform.ServiceDefaults/", "Platform.ServiceDefaults/"]
COPY ["Platform.EventBus/", "Platform.EventBus/"]
WORKDIR "/src/Services/Catalog/Catalog.Api"
RUN dotnet build "Catalog.Api.csproj" -c Release -o /app/build --no-restore

# Stage 2: publish.
FROM build AS publish
RUN dotnet publish "Catalog.Api.csproj" -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Stage 3: final image. Only the ASP.NET Core runtime (~200 MB) and the published output.
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=publish /app/publish .
# The .NET 8 aspnet image listens on 8080 and runs as the non-root "app" user.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "Catalog.Api.dll"]
