import { bearerToken, constantTimeEqual, generateToken, hashToken } from "./security";
import { contentDisposition, signatureMatches, validateFileName } from "./files";

export interface Env {
  DB: D1Database;
  FILES: R2Bucket;
  ADMIN_REGISTRATION_KEY: string;
  MAX_FILE_SIZE_BYTES: string;
  PAIRING_LIFETIME_SECONDS: string;
  SENDER_TOKEN_LIFETIME_DAYS: string;
}

interface DeviceRow { device_id: string; computer_name: string }
interface SenderRow { device_id: string; expires_at: string }
interface PairingRow { id: string; device_id: string; status: string; expires_at: string }
interface FileRow {
  id: string; device_id: string; original_name: string; object_key: string;
  content_type: string; size: number; uploaded_at: string;
}

const jsonHeaders = { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" };

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    try {
      return await route(request, env);
    } catch (error) {
      console.error("Request failed", error instanceof Error ? error.message : "Unknown error");
      return json({ error: "Internal server error." }, 500);
    }
  }
} satisfies ExportedHandler<Env>;

async function route(request: Request, env: Env): Promise<Response> {
  const url = new URL(request.url);
  const path = url.pathname.replace(/\/+$/, "") || "/";

  if (request.method === "GET" && path === "/health")
    return json({ status: "healthy", service: "MS Transfer Cloudflare API" });
  if (request.method === "POST" && path === "/api/v1/devices/register")
    return registerDevice(request, env);
  if (request.method === "POST" && path === "/api/v1/pairings")
    return createPairing(request, env);

  const pairingStatus = path.match(/^\/api\/v1\/pairings\/([0-9a-f-]{36})$/i);
  if (request.method === "GET" && pairingStatus) return getPairingStatus(request, env, pairingStatus[1]);
  const pairingClaim = path.match(/^\/api\/v1\/pairings\/([A-Za-z0-9_-]{40,60})\/claim$/);
  if (request.method === "POST" && pairingClaim) return claimPairing(request, env, pairingClaim[1]);

  if (request.method === "POST" && path === "/api/v1/files") return uploadFile(request, env);
  if (request.method === "GET" && path === "/api/v1/files") return listFiles(request, env);
  const download = path.match(/^\/api\/v1\/files\/([0-9a-f-]{36})\/download$/i);
  if (request.method === "GET" && download) return downloadFile(request, env, download[1]);
  const deletion = path.match(/^\/api\/v1\/files\/([0-9a-f-]{36})$/i);
  if (request.method === "DELETE" && deletion) return deleteFile(request, env, deletion[1]);

  return json({ error: "Not found." }, 404);
}

async function registerDevice(request: Request, env: Env): Promise<Response> {
  const providedKey = request.headers.get("X-Admin-Key") ?? "";
  if (!env.ADMIN_REGISTRATION_KEY || !constantTimeEqual(providedKey, env.ADMIN_REGISTRATION_KEY)) return unauthorized();
  const body = await readJson(request);
  const deviceId = typeof body.deviceId === "string" ? body.deviceId.toUpperCase() : "";
  const computerName = typeof body.computerName === "string" ? body.computerName.trim() : "";
  if (!/^MSR-[A-F0-9]{12}$/.test(deviceId) || !computerName || computerName.length > 100)
    return json({ error: "Invalid device registration data." }, 400);
  const exists = await env.DB.prepare("SELECT 1 FROM devices WHERE device_id=?1").bind(deviceId).first();
  if (exists) return json({ error: "Device is already registered. Its token cannot be retrieved again." }, 409);
  const receiverToken = generateToken();
  await env.DB.prepare("INSERT INTO devices(device_id,computer_name,receiver_token_hash,created_at) VALUES(?1,?2,?3,?4)")
    .bind(deviceId, computerName, await hashToken(receiverToken), new Date().toISOString()).run();
  return json({ deviceId, receiverToken }, 201);
}

async function createPairing(request: Request, env: Env): Promise<Response> {
  const receiver = await authenticateReceiver(request, env);
  if (!receiver) return unauthorized();
  const pairingToken = generateToken();
  const pairingId = crypto.randomUUID();
  const expiresAt = new Date(Date.now() + parsePositive(env.PAIRING_LIFETIME_SECONDS, 300) * 1000).toISOString();
  await env.DB.prepare("INSERT INTO pairings(id,device_id,token_hash,status,expires_at,created_at) VALUES(?1,?2,?3,'Pending',?4,?5)")
    .bind(pairingId, receiver.device_id, await hashToken(pairingToken), expiresAt, new Date().toISOString()).run();
  return json({ pairingId, pairingToken, pairingUri: `ms-transfer://pair?token=${encodeURIComponent(pairingToken)}`, expiresAt });
}

async function getPairingStatus(request: Request, env: Env, pairingId: string): Promise<Response> {
  const receiver = await authenticateReceiver(request, env);
  if (!receiver) return unauthorized();
  const pairing = await env.DB.prepare("SELECT id,device_id,status,expires_at FROM pairings WHERE id=?1 AND device_id=?2")
    .bind(pairingId, receiver.device_id).first<PairingRow>();
  if (!pairing) return json({ error: "Pairing not found." }, 404);
  const status = pairing.status === "Pending" && Date.parse(pairing.expires_at) <= Date.now() ? "Expired" : pairing.status;
  return json({ pairingId: pairing.id, status, expiresAt: pairing.expires_at });
}

async function claimPairing(request: Request, env: Env, pairingToken: string): Promise<Response> {
  const pairing = await env.DB.prepare("SELECT id,device_id,status,expires_at FROM pairings WHERE token_hash=?1")
    .bind(await hashToken(pairingToken)).first<PairingRow>();
  if (!pairing) return json({ error: "Pairing not found." }, 404);
  if (pairing.status !== "Pending" || Date.parse(pairing.expires_at) <= Date.now())
    return json({ error: "Pairing is expired or already claimed." }, 400);
  const body = await readJson(request);
  const iphoneName = typeof body.iphoneName === "string" ? body.iphoneName.trim().slice(0, 100) : null;
  const senderToken = generateToken();
  const expiresAt = new Date(Date.now() + parsePositive(env.SENDER_TOKEN_LIFETIME_DAYS, 365) * 86_400_000).toISOString();
  const result = await env.DB.batch([
    env.DB.prepare("INSERT INTO senders(token_hash,device_id,iphone_name,expires_at,created_at) VALUES(?1,?2,?3,?4,?5)")
      .bind(await hashToken(senderToken), pairing.device_id, iphoneName, expiresAt, new Date().toISOString()),
    env.DB.prepare("UPDATE pairings SET status='Claimed' WHERE id=?1 AND status='Pending'").bind(pairing.id)
  ]);
  if (!result.every(item => item.success)) return json({ error: "Pairing could not be claimed." }, 409);
  return json({ deviceId: pairing.device_id, senderToken, expiresAt });
}

async function uploadFile(request: Request, env: Env): Promise<Response> {
  const sender = await authenticateSender(request, env);
  if (!sender) return unauthorized();
  const contentLength = Number(request.headers.get("content-length") ?? "0");
  const maximum = parsePositive(env.MAX_FILE_SIZE_BYTES, 99_614_720);
  if (contentLength > maximum + 1_048_576) return json({ error: "Payload too large." }, 413);
  if (!request.headers.get("content-type")?.toLowerCase().startsWith("multipart/form-data"))
    return json({ error: "multipart/form-data is required." }, 400);
  const form = await request.formData();
  const value = form.get("file");
  if (!(value instanceof File) || value.size === 0) return json({ error: "A file is required." }, 400);
  if (value.size > maximum) return json({ error: "File exceeds the 95 MB limit." }, 413);
  let details: ReturnType<typeof validateFileName>;
  try { details = validateFileName(value.name); }
  catch (error) { return json({ error: error instanceof Error ? error.message : "Invalid file." }, 400); }
  const signature = new Uint8Array(await value.slice(0, 8).arrayBuffer());
  if (!signatureMatches(signature, details.contentType)) return json({ error: "File content does not match its extension." }, 400);
  const id = crypto.randomUUID();
  const objectKey = `${sender.device_id}/${id}${details.extension}`;
  await env.FILES.put(objectKey, value.stream(), {
    httpMetadata: { contentType: details.contentType },
    customMetadata: { originalName: encodeURIComponent(details.safeName) }
  });
  const uploadedAt = new Date().toISOString();
  try {
    await env.DB.prepare("INSERT INTO files(id,device_id,original_name,object_key,content_type,size,uploaded_at) VALUES(?1,?2,?3,?4,?5,?6,?7)")
      .bind(id, sender.device_id, details.safeName, objectKey, details.contentType, value.size, uploadedAt).run();
  } catch (error) {
    await env.FILES.delete(objectKey);
    throw error;
  }
  return json({ id, fileName: details.safeName, contentType: details.contentType, size: value.size, uploadedAt }, 201);
}

async function listFiles(request: Request, env: Env): Promise<Response> {
  const receiver = await authenticateReceiver(request, env);
  if (!receiver) return unauthorized();
  const rows = await env.DB.prepare("SELECT id,original_name,content_type,size,uploaded_at FROM files WHERE device_id=?1 ORDER BY uploaded_at DESC LIMIT 500")
    .bind(receiver.device_id).all<Pick<FileRow, "id" | "original_name" | "content_type" | "size" | "uploaded_at">>();
  return json(rows.results.map(fileResponse));
}

async function downloadFile(request: Request, env: Env, id: string): Promise<Response> {
  const receiver = await authenticateReceiver(request, env);
  if (!receiver) return unauthorized();
  const file = await findFile(env, id, receiver.device_id);
  if (!file) return json({ error: "File not found." }, 404);
  const object = await env.FILES.get(file.object_key);
  if (!object) return json({ error: "File data not found." }, 404);
  return new Response(object.body, {
    headers: {
      "content-type": file.content_type,
      "content-length": String(file.size),
      "content-disposition": contentDisposition(file.original_name),
      "cache-control": "private, no-store",
      "x-content-type-options": "nosniff"
    }
  });
}

async function deleteFile(request: Request, env: Env, id: string): Promise<Response> {
  const receiver = await authenticateReceiver(request, env);
  if (!receiver) return unauthorized();
  const file = await findFile(env, id, receiver.device_id);
  if (!file) return json({ error: "File not found." }, 404);
  await env.FILES.delete(file.object_key);
  await env.DB.prepare("DELETE FROM files WHERE id=?1 AND device_id=?2").bind(id, receiver.device_id).run();
  return new Response(null, { status: 204 });
}

async function authenticateReceiver(request: Request, env: Env): Promise<DeviceRow | null> {
  const token = bearerToken(request);
  if (!token) return null;
  return env.DB.prepare("SELECT device_id,computer_name FROM devices WHERE receiver_token_hash=?1")
    .bind(await hashToken(token)).first<DeviceRow>();
}

async function authenticateSender(request: Request, env: Env): Promise<SenderRow | null> {
  const token = bearerToken(request);
  if (!token) return null;
  const sender = await env.DB.prepare("SELECT device_id,expires_at FROM senders WHERE token_hash=?1")
    .bind(await hashToken(token)).first<SenderRow>();
  return sender && Date.parse(sender.expires_at) > Date.now() ? sender : null;
}

async function findFile(env: Env, id: string, deviceId: string): Promise<FileRow | null> {
  return env.DB.prepare("SELECT id,device_id,original_name,object_key,content_type,size,uploaded_at FROM files WHERE id=?1 AND device_id=?2")
    .bind(id, deviceId).first<FileRow>();
}

async function readJson(request: Request): Promise<Record<string, unknown>> {
  try { return await request.json<Record<string, unknown>>(); }
  catch { return {}; }
}

function fileResponse(row: Pick<FileRow, "id" | "original_name" | "content_type" | "size" | "uploaded_at">) {
  return { id: row.id, fileName: row.original_name, contentType: row.content_type, size: row.size, uploadedAt: row.uploaded_at };
}

function json(value: unknown, status = 200): Response {
  return new Response(JSON.stringify(value), { status, headers: jsonHeaders });
}

function unauthorized(): Response {
  return json({ error: "Unauthorized." }, 401);
}

function parsePositive(value: string | undefined, fallback: number): number {
  const number = Number(value);
  return Number.isFinite(number) && number > 0 ? number : fallback;
}

