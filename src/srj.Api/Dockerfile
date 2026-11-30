# BUILD
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy project files
COPY ["srj.Api/srj.Api.csproj", "srj.Api/"]
COPY ["srj.Infrastructure/srj.Infrastructure.csproj", "srj.Infrastructure/"]
COPY ["srj.Application/srj.Application.csproj", "srj.Application/"]
COPY ["srj.Domain/srj.Domain.csproj", "srj.Domain/"]

# Restore dependencies
RUN dotnet restore "srj.Api/srj.Api.csproj"

# Copy remaining source files
COPY . .

# Publish API
WORKDIR /src/srj.Api
RUN dotnet publish "srj.Api.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore

# RUNTIME
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080

EXPOSE 8080

ENTRYPOINT ["dotnet", "srj.Api.dll"]