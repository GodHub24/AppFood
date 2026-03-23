FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY NuGet.Config ./
COPY Directory.Build.props ./
COPY ServerFood/ServerFood.csproj ServerFood/
RUN dotnet restore ServerFood/ServerFood.csproj --configfile NuGet.Config

COPY ServerFood/ ServerFood/
RUN dotnet publish ServerFood/ServerFood.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN adduser --disabled-password --gecos "" --uid 10001 appfood \
    && mkdir -p /var/lib/appfood \
    && chown -R appfood:appfood /var/lib/appfood

COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://0.0.0.0:5032 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    APPFOOD_STORAGE_ROOT=/var/lib/appfood

USER appfood
EXPOSE 5032
VOLUME ["/var/lib/appfood"]

ENTRYPOINT ["dotnet", "ServerFood.dll"]
