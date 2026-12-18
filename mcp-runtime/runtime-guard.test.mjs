import assert from "node:assert/strict";
import test from "node:test";
import { authorize, childEnv } from "./runtime-guard.mjs";

test("authorize rejects a missing or wrong bearer", () => {
  assert.equal(authorize({ headers: {} }, ""), false);
  assert.equal(authorize({ headers: {} }, "secret"), false);
  assert.equal(authorize({ headers: { authorization: "Bearer no" } }, "secret"), false);
  assert.equal(authorize({ headers: { authorization: "Bearer secret" } }, "secret"), true);
});

test("childEnv does not inherit sidecar secrets", () => {
  process.env.MCP_RUNTIME_TOKEN = "sidecar-secret";
  const env = childEnv({ NODE_OPTIONS: "--require evil", ZUORA_CLIENT_ID: "tenant" });
  assert.equal(env.MCP_RUNTIME_TOKEN, undefined);
  assert.equal(env.NODE_OPTIONS, undefined);
  assert.equal(env.ZUORA_CLIENT_ID, "tenant");
  if (process.env.PATH) assert.equal(env.PATH, process.env.PATH);
});
