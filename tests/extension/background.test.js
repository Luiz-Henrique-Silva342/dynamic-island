import assert from "node:assert/strict";
import { test } from "node:test";
import { setTimeout as delay } from "node:timers/promises";

// Navegador de mentira: só o que background.js usa.
const event = () => {
  const listeners = [];
  return { addListener: (f) => listeners.push(f), emit: (...args) => listeners.forEach((f) => f(...args)) };
};
const calls = [];
const ports = [];
let tabs = [{ id: 7, windowId: 1, url: "https://web.whatsapp.com/", title: "(3) WhatsApp" }];
let downloads = [];
globalThis.chrome = {
  downloads: {
    onCreated: event(),
    onChanged: event(),
    search: async (query) => downloads.filter((item) => !query.state || item.state === query.state),
    show: (id) => calls.push(["show", id]),
  },
  runtime: {
    onStartup: event(),
    onInstalled: event(),
    connectNative(host) {
      const port = { host, sent: [], onMessage: event(), onDisconnect: event(), postMessage: (m) => port.sent.push(m) };
      ports.push(port);
      return port;
    },
  },
  tabs: {
    onUpdated: event(),
    onRemoved: event(),
    query: async () => tabs,
    update: async (id, change) => calls.push(["tab", id, change]),
  },
  windows: { update: async (id, change) => calls.push(["window", id, change]) },
  alarms: { onAlarm: event(), create() {} },
  action: { setBadgeText: ({ text }) => calls.push(["badge", text]), setTitle() {} },
};
await import("../../extension/background.js");
const settle = () => delay(300);

test("envia, evita repetir, abre a aba e reconecta", async () => {
  await settle();
  assert.equal(ports[0].host, "com.dynamicisland.bridge");
  assert.deepEqual(ports[0].sent, [{ sites: [{ id: "whatsapp", unread: 3 }], downloads: [] }]);

  chrome.tabs.onUpdated.emit(7, { title: "(3) WhatsApp" });
  await settle();
  assert.equal(ports[0].sent.length, 1);

  ports[0].onMessage.emit({ open: "whatsapp" });
  await settle();
  assert.deepEqual(calls.filter(([kind]) => kind !== "badge"), [
    ["tab", 7, { active: true }],
    ["window", 1, { focused: true }],
  ]);

  ports[0].onDisconnect.emit();
  assert.deepEqual(calls.at(-1), ["badge", "!"]);
  chrome.alarms.onAlarm.emit();
  await settle();
  assert.deepEqual(ports[1].sent, [{ sites: [{ id: "whatsapp", unread: 3 }], downloads: [] }]);

  tabs = [];
  chrome.tabs.onUpdated.emit(7, { status: "loading" });
  await settle();
  assert.deepEqual(ports[1].sent.at(-1), { sites: [], downloads: [] });
});

test("acompanha o download até o fim e mostra o arquivo na pasta", async () => {
  const port = ports.at(-1);
  const item = { id: 5, filename: "C:\\Users\\x\\a.zip", state: "in_progress", bytesReceived: 10, totalBytes: 100 };
  downloads = [item];
  chrome.downloads.onCreated.emit(item);
  await settle();
  assert.deepEqual(port.sent.at(-1).downloads, [
    { id: 5, name: "a.zip", state: "running", received: 10, total: 100 },
  ]);

  // Sem nenhum evento: o progresso vem da releitura periódica.
  downloads = [{ ...item, bytesReceived: 60 }];
  await delay(1200);
  assert.equal(port.sent.at(-1).downloads[0].received, 60);

  downloads = [];
  await delay(1200);
  assert.deepEqual(port.sent.at(-1).downloads, []);

  port.onMessage.emit({ show: 5 });
  assert.deepEqual(calls.at(-1), ["show", 5]);
});
