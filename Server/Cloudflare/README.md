# MS Transfer API on Cloudflare

This is the free-hosting implementation of MS Transfer Server:

- Cloudflare Workers: HTTPS API
- D1: device, pairing, token-digest, and file metadata
- R2: encrypted-at-rest object storage for uploaded files

The previous ASP.NET Core implementation remains in the parent `Server` directory as a reference. Do not deploy both against the same clients.

## Local validation

```powershell
npm install
npm run check
npm run deploy:dry
```

## One-time Cloudflare setup

Never paste account passwords or API tokens into source files.

```powershell
npx wrangler login
npx wrangler d1 create ms-transfer-db
npx wrangler r2 bucket create ms-transfer-files
```

Copy the D1 `database_id` returned by Wrangler into `wrangler.jsonc`, replacing the all-zero placeholder. Then apply the migration and create the administrative registration secret:

```powershell
npx wrangler d1 migrations apply ms-transfer-db --remote
npx wrangler secret put ADMIN_REGISTRATION_KEY
npm run deploy
```

The deployed URL will be similar to `https://ms-transfer-api.<your-subdomain>.workers.dev`.

## Security notes

- Device registration requires `X-Admin-Key`; the key is stored only as a Cloudflare secret.
- Receiver, sender, and pairing tokens are random 256-bit values. Only SHA-256 digests are stored in D1.
- Pairing expires after five minutes.
- File extension and magic bytes are validated.
- Downloads require the receiver bearer token and use `no-store`.
- The practical upload limit is 95 MB to stay below Cloudflare Free's 100 MB request limit after multipart overhead.

