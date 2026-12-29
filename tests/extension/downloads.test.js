import assert from "node:assert/strict";
import { test } from "node:test";
import { listDownloads } from "../../extension/downloads.js";

const item = (id, extra) => ({
  id, filename: `C:\\pasta\\${id}.zip`, url: "https://x.test/segredo", state: "in_progress", bytesReceived: 1, totalBytes: 2, ...extra,
});
const list = (active, ended = []) =>
  listDownloads({ search: async (query) => (query.state ? active : ended) }, 0);

test("descreve cada situação", async () => {
  const states = async (extra) => (await list([], [item(1, extra)]))[0].state;
  assert.equal(await states({ state: "complete" }), "done");
  assert.equal(await states({ state: "interrupted", error: "USER_CANCELED" }), "canceled");
  assert.equal(await states({ state: "interrupted", error: "NETWORK_FAILED" }), "failed");
  assert.equal(await states({ paused: true }), "paused");
});

test("envia só nome, tamanho e situação", async () => {
  assert.deepEqual(await list([item(1)]), [{ id: 1, name: "1.zip", state: "running", received: 1, total: 2 }]);
});

test("ignora a janela anônima, não repete e limita a quantidade", async () => {
  assert.deepEqual(await list([item(1, { incognito: true })]), []);
  assert.equal((await list([item(1)], [item(1)])).length, 1);
  assert.equal((await list(Array.from({ length: 30 }, (_, id) => item(id)))).length, 20);
});

test("percebe a falha de um download que o Chrome não marcou como terminado", async () => {
  const failed = item(4, { state: "interrupted", error: "NETWORK_FAILED" });
  const api = { search: async (query) => (query.id === 4 ? [failed] : []) };
  assert.equal((await listDownloads(api, 0, [4]))[0].state, "failed");
});
