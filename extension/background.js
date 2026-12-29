import { listDownloads } from "./downloads.js";
import { SITES, SiteTracker, pickTab } from "./sites.js";

const HOST = "com.dynamicisland.bridge";
const RECONNECT_ALARM = "reconnect";
const REFRESH_DELAY_MS = 200;
const DOWNLOAD_REFRESH_MS = 1000;
const PATTERNS = SITES.map((site) => site.pattern);

const tracker = new SiteTracker();
let port = null;
let lastSent = "";
let refreshTimer;
let activeDownloads = [];

function connect() {
  if (port) {
    return;
  }

  const opened = chrome.runtime.connectNative(HOST);
  port = opened;
  lastSent = "";
  opened.onMessage.addListener((message) => {
    if (typeof message?.open === "string") {
      openSite(message.open).catch(console.error);
    } else if (Number.isInteger(message?.show)) {
      chrome.downloads.show(message.show);
    }
  });
  opened.onDisconnect.addListener(() => {
    console.warn("Ponte com a ilha desconectada:", chrome.runtime.lastError?.message);
    port = null;
    showStatus(false);
  });
  showStatus(true);
}

function showStatus(isConnected) {
  chrome.action.setBadgeText({ text: isConnected ? "" : "!" });
  chrome.action.setTitle({
    title: isConnected
      ? "Dynamic Island"
      : "Sem conexão com a Dynamic Island. Rode o instalador da Dynamic Island.",
  });
}

async function refresh() {
  const sites = tracker.update(await chrome.tabs.query({ url: PATTERNS }));
  const downloads = chrome.downloads ? await listDownloads(chrome.downloads, Date.now(), activeDownloads) : [];
  activeDownloads = downloads.filter(({ state }) => state === "running" || state === "paused").map(({ id }) => id);
  const message = JSON.stringify({ sites, downloads });
  if (port && message !== lastSent) {
    port.postMessage({ sites, downloads });
    lastSent = message;
  }

  // O Chrome não avisa sobre o progresso, então a lista é relida enquanto não estiver vazia.
  if (downloads.length > 0) {
    scheduleRefresh(DOWNLOAD_REFRESH_MS);
  }
}

// O título muda várias vezes enquanto a página carrega.
function scheduleRefresh(delay = REFRESH_DELAY_MS) {
  clearTimeout(refreshTimer);
  refreshTimer = setTimeout(() => refresh().catch(console.error), delay);
}

async function openSite(siteId) {
  const tab = pickTab(await chrome.tabs.query({ url: PATTERNS }), siteId);
  if (tab) {
    await chrome.tabs.update(tab.id, { active: true });
    await chrome.windows.update(tab.windowId, { focused: true });
  }
}

function start() {
  connect();
  scheduleRefresh();
}

chrome.tabs.onUpdated.addListener((_id, change) => {
  // Quando a aba sai para um site sem permissão, o Chrome só informa o status.
  if (change.title !== undefined || change.url !== undefined || change.status !== undefined) {
    scheduleRefresh();
  }
});
chrome.tabs.onRemoved.addListener(() => scheduleRefresh());

// Sem a permissão (extensão atualizada, mas ainda não recarregada), os sites continuam funcionando.
chrome.downloads?.onCreated.addListener(() => scheduleRefresh());
chrome.downloads?.onChanged.addListener(() => scheduleRefresh());
chrome.alarms.onAlarm.addListener(start);
chrome.runtime.onStartup.addListener(start);
chrome.runtime.onInstalled.addListener(start);

// Recupera a conexão se a ponte for instalada depois ou reiniciar.
chrome.alarms.create(RECONNECT_ALARM, { periodInMinutes: 1 });
start();
