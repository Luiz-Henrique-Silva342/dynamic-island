// Regras de leitura de cada site. Só o número de não lidas sai daqui: título, e-mail e
// endereço da página nunca são enviados para fora do navegador.

/**
 * read() devolve a conta e o número de não lidas, ou unread = null quando a página
 * aberta não mostra o total (carregando, ou uma mensagem aberta no Gmail).
 */
export const SITES = [
  {
    id: "whatsapp",
    pattern: "https://web.whatsapp.com/*",
    read(url, title) {
      const count = /^\((\d+)\+?\)\s/.exec(title);
      if (count) {
        return { account: "", unread: Number(count[1]) };
      }
      return { account: "", unread: title.includes("WhatsApp") ? 0 : null };
    },
  },
  {
    id: "gmail",
    pattern: "https://mail.google.com/*",
    read(url, title) {
      const account = /^\/mail\/u\/(\d+)/.exec(url.pathname)?.[1] ?? "0";

      // Fora da caixa de entrada o título é o assunto da mensagem, que pode ter qualquer número.
      // Escrever um e-mail só acrescenta "?compose=..." e mantém o título da caixa de entrada.
      const isMainWindow = /^\/mail(\/u\/\d+)?\/?$/.test(url.pathname) && !url.searchParams.has("view");
      const isInbox = isMainWindow && /^(#inbox(\/p\d+)?)?$/.test(url.hash.split("?")[0]);
      if (!isInbox || !/ - \S+@\S+ - /.test(title)) {
        return { account, unread: null };
      }

      const count = /^[^()]*\((\d[\d.,\s]*)\) - /.exec(title);
      return { account, unread: count ? Number(count[1].replace(/\D/g, "")) : 0 };
    },
  },
];

function readTab(tab) {
  if (!tab.url) {
    return null;
  }

  const url = new URL(tab.url);
  const site = SITES.find((item) => new URL(item.pattern).origin === url.origin);
  return site ? { site, ...site.read(url, tab.title ?? "") } : null;
}

/** Junta as abas abertas em um total por site. */
export class SiteTracker {
  #lastKnown = new Map();

  /** @returns {{ id: string, unread: number }[]} */
  update(tabs) {
    const current = new Map();
    for (const reading of tabs.map(readTab).filter(Boolean)) {
      const key = `${reading.site.id}|${reading.account}`;
      const entry = current.get(key) ?? { id: reading.site.id, unread: null };
      if (reading.unread !== null) {
        // A mesma conta em duas abas conta uma vez só.
        entry.unread = Math.max(entry.unread ?? 0, reading.unread);
      }
      current.set(key, entry);
    }

    const totals = new Map();
    for (const [key, entry] of current) {
      const unread = entry.unread ?? this.#lastKnown.get(key) ?? null;
      entry.unread = unread;
      totals.set(entry.id, (totals.get(entry.id) ?? 0) + (unread ?? 0));
    }

    this.#lastKnown = new Map(
      [...current].filter(([, entry]) => entry.unread !== null).map(([key, entry]) => [key, entry.unread]),
    );
    return [...totals].map(([id, unread]) => ({ id, unread }));
  }
}

/** A aba do site com mais não lidas, para abrir ao clicar na ilha. */
export function pickTab(tabs, siteId) {
  return tabs
    .map((tab) => ({ tab, reading: readTab(tab) }))
    .filter(({ reading }) => reading?.site.id === siteId)
    .sort((a, b) => (b.reading.unread ?? -1) - (a.reading.unread ?? -1))[0]?.tab;
}
