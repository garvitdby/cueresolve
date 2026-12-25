# CueResolve

Production management for small theatre groups: schedules, prompt books, props and call sheets. Work in progress.

```
Browser (React) -> Cloudflare Worker (static files, /api proxy) -> ASP.NET Core 10 on Render -> Postgres on Neon
```

## Run locally

Needs the .NET 10 SDK, Node 24+ and Docker.

```
docker compose up -d --wait
dotnet run --project src/CueResolve.Api
```

In a second terminal:

```
cd web
npm install
cp .dev.vars.example .dev.vars
npm run dev
```

### Google sign-in

The app runs without it, but nobody can sign in. In the [Google Cloud console](https://console.cloud.google.com/auth/clients), create an OAuth client of type "Web application" with these redirect URIs:

```
http://localhost:5173/api/auth/google/callback
https://<your domain>/api/auth/google/callback
```

Then store its ID and secret outside the repo:

```
dotnet user-secrets set "Google:ClientId" "<id>" --project src/CueResolve.Api
dotnet user-secrets set "Google:ClientSecret" "<secret>" --project src/CueResolve.Api
```

In production, set `Google__ClientId` and `Google__ClientSecret` as environment variables. The API will not start without them.

## Test

```
dotnet test          # needs Docker running
cd web && npm test
```

After changing an endpoint, run `dotnet build`, then `npm run types` in `web/`, and commit both generated files.

## Add a migration

```
dotnet tool restore
dotnet ef migrations add <Name> -p src/CueResolve.Infrastructure -s src/CueResolve.Api -o Persistence/Migrations
```

Migrations are applied when the API starts.
