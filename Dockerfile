FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app
COPY global.json Directory.Build.props ./
COPY src/CueResolve.Domain/*.csproj src/CueResolve.Domain/
COPY src/CueResolve.Application/*.csproj src/CueResolve.Application/
COPY src/CueResolve.Infrastructure/*.csproj src/CueResolve.Infrastructure/
COPY src/CueResolve.Api/*.csproj src/CueResolve.Api/
RUN dotnet restore src/CueResolve.Api
COPY src src
RUN dotnet publish src/CueResolve.Api -c Release -o /out --no-restore -p:OpenApiGenerateDocumentsOnBuild=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CueResolve.Api.dll"]
