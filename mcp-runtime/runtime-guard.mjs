import { timingSafeEqual } from "node:crypto";

const DENIED = new Set([
  "path",
  "pathext",
  "systemroot",
  "node_options",
  "ld_preload",
  "ld_library_path",
  "mcp_runtime_token",
  "sandbox_runtime_token",
]);

/**
 * @param {import("node:http").IncomingMessage} req
 * @param {string | undefined} expected
 */
export function authorize(req, expected) {
  const token = String(expected || "");
  if (!token) return false;
  const header = String(req.headers.authorization || "");
  const prefix = "Bearer ";
  if (!header.startsWith(prefix)) return false;
  const presented = header.slice(prefix.length).trim();
  const a = Buffer.from(presented);
  const b = Buffer.from(token);
  if (a.length !== b.length) return false;
  return timingSafeEqual(a, b);
}

/**
 * Child environment: PATH (and Windows baselines) plus the caller env.
 * Does not inherit the sidecar process environment.
 * @param {Record<string, string> | undefined} requested
 */
export function childEnv(requested) {
  /** @type {Record<string, string>} */
  const env = {};
  if (process.env.PATH) env.PATH = process.env.PATH;
  if (process.platform === "win32") {
    if (process.env.SystemRoot) env.SystemRoot = process.env.SystemRoot;
    if (process.env.PATHEXT) env.PATHEXT = process.env.PATHEXT;
  }
  if (requested && typeof requested === "object") {
    for (const [key, value] of Object.entries(requested)) {
      if (!key || DENIED.has(key.toLowerCase())) continue;
      if (typeof value === "string") env[key] = value;
    }
  }
  return env;
}
