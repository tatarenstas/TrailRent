# Multi-stage build for the API Gateway. Build from the REPOSITORY ROOT:
#   docker build -t gateway:v1 -f Platform.ApiGateway/Dockerfile .

# Stage 1: build in the SDK image (~800 MB).
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
# .csproj files first: the restore layer is cached until a project file changes.
COPY ["Platform.ApiGateway/Platform.ApiGateway.csproj", "Platform.ApiGateway/"]
COPY ["Platform.ServiceDefaults/Platform.ServiceDefaults.csproj", "Platform.ServiceDefaults/"]
RUN dotnet restore "Platform.ApiGateway/Platform.ApiGateway.csproj"
COPY ["Platform.ApiGateway/", "Platform.ApiGateway/"]
COPY ["Platform.ServiceDefaults/", "Platform.ServiceDefaults/"]
WORKDIR "/src/Platform.ApiGateway"
RUN dotnet build "Platform.ApiGateway.csproj" -c Release -o /app/build --no-restore

# Stage 2: publish.
FROM build AS publish
RUN dotnet publish "Platform.ApiGateway.csproj" -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Stage 3: final image with only the ASP.NET Core runtime (~200 MB).
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "Platform.ApiGateway.dll"]
