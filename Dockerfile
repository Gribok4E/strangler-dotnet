FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /source

COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Gateway/Gateway.csproj src/Gateway/
COPY src/Invoices.Service/Invoices.Service.csproj src/Invoices.Service/
COPY src/Legacy.App/Legacy.App.csproj src/Legacy.App/
RUN dotnet restore src/Gateway/Gateway.csproj -a $TARGETARCH \
    && dotnet restore src/Invoices.Service/Invoices.Service.csproj -a $TARGETARCH \
    && dotnet restore src/Legacy.App/Legacy.App.csproj -a $TARGETARCH

COPY src/ src/
RUN dotnet publish src/Gateway/Gateway.csproj -c Release -a $TARGETARCH --no-restore -o /app/gateway \
    && dotnet publish src/Invoices.Service/Invoices.Service.csproj -c Release -a $TARGETARCH --no-restore -o /app/invoices \
    && dotnet publish src/Legacy.App/Legacy.App.csproj -c Release -a $TARGETARCH --no-restore -o /app/legacy

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
RUN apt-get -o Acquire::Retries=5 update \
    && apt-get -o Acquire::Retries=5 install -y --no-install-recommends curl libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
EXPOSE 8080

FROM base AS legacy
COPY --from=build /app/legacy .
USER $APP_UID
ENTRYPOINT ["dotnet", "Legacy.App.dll"]

FROM base AS invoices
COPY --from=build /app/invoices .
USER $APP_UID
ENTRYPOINT ["dotnet", "Invoices.Service.dll"]

FROM base AS gateway
COPY --from=build /app/gateway .
USER $APP_UID
ENTRYPOINT ["dotnet", "Gateway.dll"]
