# Notes

## Status
Phase 0 (skeleton) built locally. Not deployed. Next: deploy, then Phase 1 (Google sign-in, organizations, roles).

## Decisions
- .NET 10 LTS. Keep EF Core and Npgsql on 10.x; the newest Npgsql provider targets .NET 11.
- TypeScript is pinned to 5.9 because openapi-typescript needs the 5.x compiler API.
- Browser traffic goes through the Worker so cookies are first-party. The Worker sends `X-Proxy-Secret`; the API refuses anything else except `/health`.
- Data Protection keys live in Postgres because Render wipes its disk on restart.
- `/health` must not touch the database, or it would keep Neon awake.
- Local Postgres uses port 5434.

## Deploying
- **Neon:** the project is linked (`neon.ts`, `.neon`); CLI credentials are in the ignored `.env.local`. The .NET app does not read that file. In the Neon console choose Connect, turn pooling off, and copy the connection string in **.NET** format (not the `postgresql://` URL). Add `;GSS Encryption Mode=Disable` to silence a harmless Kerberos warning at startup.
- **Render:** free web service, Docker, health check path `/health`. Set `ConnectionStrings__Default` and `Proxy__Secret`. Do not add a payment card: without one, going over the 5 GB monthly bandwidth suspends the service instead of billing.
- **Cloudflare:** set `API_ORIGIN` in `web/cloudflare.config.ts` to the Render URL and `PROXY_SECRET` to the same value as `Proxy__Secret`.
