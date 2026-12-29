# The base image is pinned, and the label says which one this was built on, so that a script can tell when a newer one is out. To update: put the new digest here and rebuild.
ARG BASE=mcr.microsoft.com/dotnet/aspnet:10.0-alpine@sha256:9dd98219c969bce690111b002347724bbcb903c4604ec3bd09b452ed640b816a
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src
COPY HouseDashboard.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /app --no-restore

FROM ${BASE}
ARG BASE
LABEL base-image=${BASE}
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080 DOTNET_EnableDiagnostics=0
USER $APP_UID
ENTRYPOINT ["dotnet", "HouseDashboard.dll"]
