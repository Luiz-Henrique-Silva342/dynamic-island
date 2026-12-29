// Só o nome do arquivo, os tamanhos e a situação saem daqui: a pasta e o endereço de
// origem nunca são enviados para fora do navegador.

/** Por quanto tempo um download terminado continua na lista, para a ilha avisar. */
export const FINISHED_FOR_MS = 10_000;
const MAX_DOWNLOADS = 20;
const MAX_NAME_LENGTH = 120;

function stateOf(item) {
  if (item.state === "complete") {
    return "done";
  }
  if (item.state === "interrupted") {
    return item.error?.startsWith("USER_") ? "canceled" : "failed";
  }
  return item.paused ? "paused" : "running";
}

function describe(item) {
  return {
    id: item.id,
    name: item.filename.split(/[\\/]/).at(-1).slice(0, MAX_NAME_LENGTH),
    state: stateOf(item),
    received: item.bytesReceived,
    total: item.totalBytes,
  };
}

/**
 * Os downloads em andamento e os que acabaram de terminar.
 * @param {number[]} watched Os que estavam em andamento na leitura anterior. Um download que
 * falha, mas ainda pode ser retomado, pode não ter hora de término e escaparia da busca.
 */
export async function listDownloads(api, now, watched = []) {
  const endedAfter = new Date(now - FINISHED_FOR_MS).toISOString();
  const found = await Promise.all([
    api.search({ endedAfter }),
    ...watched.map((id) => api.search({ id })),
    api.search({ state: "in_progress" }),
  ]);
  const byId = new Map(found.flat().map((item) => [item.id, item]));
  return [...byId.values()]
    .filter((item) => !item.incognito)
    .sort((a, b) => b.id - a.id)
    .slice(0, MAX_DOWNLOADS)
    .map(describe);
}
