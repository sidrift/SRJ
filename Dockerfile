# =========================
# BUILD
# =========================
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /app

# Copy project files
COPY src/srj.Api/srj.Api.csproj src/srj.Api/
COPY src/srj.Application/srj.Application.csproj src/srj.Application/
COPY src/srj.Domain/srj.Domain.csproj src/srj.Domain/
COPY src/srj.Infrastructure/srj.Infrastructure.csproj src/srj.Infrastructure/

# Restore dependencies
RUN dotnet restore src/srj.Api/srj.Api.csproj

# Copy the remaining source code
COPY . .

# Publish API
WORKDIR /app/src/srj.Api

RUN dotnet publish srj.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# =========================
# RUNTIME
# =========================
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final

WORKDIR /app

COPY --from=build /app/publish .

# Render uses port 8080
ENV ASPNETCORE_HTTP_PORTS=8080

EXPOSE 8080

ENTRYPOINT ["dotnet", "srj.Api.dll"]