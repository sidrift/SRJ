FROM mcr.microsoft.com/dotnet/runtime:9.0 AS base
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["srj.PrintAgent/srj.PrintAgent.csproj", "srj.PrintAgent/"]
COPY ["srj.Infrastructure/srj.Infrastructure.csproj", "srj.Infrastructure/"]
COPY ["srj.Application/srj.Application.csproj", "srj.Application/"]
COPY ["srj.Domain/srj.Domain.csproj", "srj.Domain/"]
RUN dotnet restore "srj.PrintAgent/srj.PrintAgent.csproj"
COPY . .
WORKDIR "/src/srj.PrintAgent"
RUN dotnet build "./srj.PrintAgent.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./srj.PrintAgent.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "srj.PrintAgent.dll"]
