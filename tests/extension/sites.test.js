import assert from "node:assert/strict";
import { test } from "node:test";
import { SiteTracker, pickTab } from "../../extension/sites.js";

const whatsapp = (title) => ({ url: "https://web.whatsapp.com/", title });
const gmail = (title, hash = "#inbox", account = 0) => ({
  url: `https://mail.google.com/mail/u/${account}/${hash}`,
  title,
});
const unread = (...tabs) => Object.fromEntries(new SiteTracker().update(tabs).map((s) => [s.id, s.unread]));

test("WhatsApp: lê o número do título", () => {
  assert.deepEqual(unread(whatsapp("(3) WhatsApp")), { whatsapp: 3 });
  assert.deepEqual(unread(whatsapp("(12) WhatsApp Business")), { whatsapp: 12 });
  assert.deepEqual(unread(whatsapp("WhatsApp")), { whatsapp: 0 });
});

test("Gmail: lê o número em português, inglês e com milhar", () => {
  assert.deepEqual(unread(gmail("Caixa de entrada (12) - ana@example.com - Gmail")), { gmail: 12 });
  assert.deepEqual(unread(gmail("Inbox (1,234) - ana@example.com - Gmail")), { gmail: 1234 });
  assert.deepEqual(unread(gmail("Entrada (1.234) - ana@example.com - Empresa Mail")), { gmail: 1234 });
  assert.deepEqual(unread(gmail("Caixa de entrada - ana@example.com - Gmail")), { gmail: 0 });
});

test("Gmail: o assunto de uma mensagem não vira contador", () => {
  const tracker = new SiteTracker();
  tracker.update([gmail("Caixa de entrada (5) - ana@example.com - Gmail")]);
  const reading = tracker.update([gmail("Fatura (99) - ana@example.com - Gmail", "#inbox/FMfcgz")]);
  assert.deepEqual(reading, [{ id: "gmail", unread: 5 }]);
});

test("Gmail: continua contando enquanto se escreve um e-mail", () => {
  assert.deepEqual(unread(gmail("Inbox (7) - ana@example.com - Gmail", "#inbox?compose=new")), { gmail: 7 });
  assert.deepEqual(unread(gmail("Inbox (7) - ana@example.com - Gmail", "?tab=rm&ogbl#inbox")), { gmail: 7 });
});

test("Gmail: ignora o assunto em janelas separadas", () => {
  const title = "Fatura (99) - ana@example.com - Gmail";
  assert.deepEqual(unread(gmail(title, "popout?ver=1")), { gmail: 0 });
  assert.deepEqual(unread(gmail(title, "?ui=2&view=btop")), { gmail: 0 });
});

test("Gmail: mantém o último total enquanto a página carrega", () => {
  const tracker = new SiteTracker();
  tracker.update([gmail("Caixa de entrada (5) - ana@example.com - Gmail")]);
  assert.deepEqual(tracker.update([gmail("Gmail")]), [{ id: "gmail", unread: 5 }]);
});

test("soma contas diferentes, mas não abas da mesma conta", () => {
  const inbox = (count, account) => gmail(`Inbox (${count}) - a@example.com - Gmail`, "#inbox", account);
  assert.deepEqual(unread(inbox(2, 0), inbox(3, 1)), { gmail: 5 });
  assert.deepEqual(unread(inbox(2, 0), inbox(2, 0)), { gmail: 2 });
});

test("esquece o total quando a aba fecha", () => {
  const tracker = new SiteTracker();
  tracker.update([gmail("Inbox (5) - a@example.com - Gmail")]);
  assert.deepEqual(tracker.update([]), []);
  assert.deepEqual(tracker.update([gmail("Gmail")]), [{ id: "gmail", unread: 0 }]);
});

test("ignora outros sites e envia só identificador e número", () => {
  const sites = new SiteTracker().update([
    { url: "https://example.com/", title: "(7) WhatsApp" },
    { title: "sem permissão para ver o endereço" },
    gmail("Inbox (5) - segredo@example.com - Gmail"),
  ]);
  assert.deepEqual(sites, [{ id: "gmail", unread: 5 }]);
});

test("ao abrir, escolhe a aba com mais não lidas", () => {
  const busy = whatsapp("(4) WhatsApp");
  assert.equal(pickTab([whatsapp("WhatsApp"), busy, gmail("Gmail")], "whatsapp"), busy);
  assert.equal(pickTab([gmail("Gmail")], "whatsapp"), undefined);
});
