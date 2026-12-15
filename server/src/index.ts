/**
 * Serwer synchronizacji Budżetu domowego (Cloudflare Worker + baza D1).
 *
 * POST /api/sync   (nagłówek Authorization: Bearer <API_KEY>)
 *   zapytanie: { since: number, dzieci: [...], zobowiazania: [...], platnosci: [...], operacje: [...] }
 *   odpowiedź: { cursor: number, dzieci: [...], zobowiazania: [...], platnosci: [...], operacje: [...] }
 *
 * Aplikacja wysyła wiersze zmienione u siebie i dostaje wszystko, co zmieniło się na serwerze od `since`,
 * oraz aktualny stan wysłanych wierszy (gdyby jej zmiana przegrała konflikt).
 *
 * Konflikty: wygrywa wiersz z późniejszym czasem zmiany (Zmieniono). Wyjątki dla płatności: utworzona
 * automatycznie (Auto=1) nie nadpisuje opłaconej, a ręczne opłacenie wygrywa z automatyczną.
 *
 * Całość wykonuje się jednym db.batch(), czyli w jednej transakcji, więc licznik wersji jest spójny.
 *
 * Import wyciągów na żądanie (od 0.7.0, ten sam klucz):
 *   POST /api/import          – aplikacja zleca importerowi na HP 630 sprawdzenie poczty i Dysku teraz
 *   GET  /api/import          – stan: { zlecono, zakonczono, wynik, widziany } (czasy w ms)
 *   GET  /api/import?importer=1 – to samo, a przy okazji zapisuje, że importer działa
 *   POST /api/import/wynik    – importer zapisuje wynik przejścia: { wynik: string }
 */

export interface Env {
  DB: D1Database;
  API_KEY: string;
}

interface TableDef {
  name: string;
  json: "dzieci" | "zobowiazania" | "platnosci" | "operacje";
  cols: string[];
  /** kiedy wiersz z aplikacji nadpisuje wiersz na serwerze; domyślnie: późniejsza zmiana wygrywa */
  conflictWhere?: string;
}

const TABLES: TableDef[] = [
  { name: "Dzieci", json: "dzieci", cols: ["Id", "Imie", "Zmieniono", "Usuniete"] },
  {
    name: "Zobowiazania",
    json: "zobowiazania",
    cols: [
      "Id", "Nazwa", "Kategoria", "KwotaGr", "DzienPlatnosci", "CoIleMiesiecy", "DataStartu", "DataKonca",
      "Odbiorca", "NrKonta", "DzieckoId", "Miejsce", "Harmonogram", "Aktywne", "Uwagi", "Zmieniono", "Usuniete",
    ],
  },
  {
    name: "Platnosci",
    json: "platnosci",
    cols: [
      "Id", "ZobowiazanieId", "Rok", "Miesiac", "Termin", "KwotaGr", "Oplacone", "DataZaplaty", "Uwagi",
      "Auto", "Zmieniono", "Usuniete",
    ],
    // 1) automatycznie utworzona płatność nigdy nie nadpisuje opłaconej,
    // 2) ręczne opłacenie zawsze wygrywa z automatyczną, nawet jeśli ta jest nowsza
    //    (np. telefon offline opłacił, a komputer w międzyczasie zmienił kwotę zobowiązania).
    conflictWhere: `
      (excluded.Zmieniono >= Platnosci.Zmieniono
         AND NOT (excluded.Auto = 1 AND Platnosci.Oplacone = 1 AND Platnosci.Usuniete = 0))
      OR (excluded.Auto = 0 AND excluded.Oplacone = 1 AND excluded.Usuniete = 0 AND Platnosci.Auto = 1)`,
  },
  {
    // od 0.2.0: operacje z wyciągów bankowych; starsze aplikacje nie wysyłają tego klucza i ignorują go w odpowiedzi
    name: "Operacje",
    json: "operacje",
    cols: [
      "Id", "Bank", "Rachunek", "DataOperacji", "DataKsiegowania", "Rodzaj", "KwotaGr", "Kontrahent", "NrKonta",
      "Tytul", "Kategoria", "PlatnoscId", "Zmieniono", "Usuniete",
    ],
  },
];

const MAX_ROWS_PER_TABLE = 1000;

/** INSERT ... SELECT z json_each – jedno zapytanie na tabelę, niezależnie od liczby wierszy. */
function upsertSql(t: TableDef): string {
  const cols = t.cols.join(", ");
  const extract = t.cols.map((c) => `json_extract(value, '$.${c}')`).join(", ");
  const set = t.cols.slice(1).map((c) => `${c} = excluded.${c}`).join(", ");
  return `
    INSERT INTO ${t.name} (${cols}, Wersja)
    SELECT ${extract}, (SELECT V FROM Seq WHERE Id = 1)
    FROM json_each(?1) WHERE true
    ON CONFLICT(Id) DO UPDATE SET ${set}, Wersja = excluded.Wersja
    WHERE ${t.conflictWhere ?? `excluded.Zmieniono >= ${t.name}.Zmieniono`}`;
}

function selectSql(t: TableDef): string {
  return `
    SELECT ${t.cols.join(", ")} FROM ${t.name}
    WHERE Wersja > ?1 OR Id IN (SELECT json_extract(value, '$.Id') FROM json_each(?2))
    ORDER BY Wersja`;
}

function json(data: unknown, status = 200): Response {
  return new Response(JSON.stringify(data), {
    status,
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" },
  });
}

/** Porównanie odporne na pomiar czasu. */
function safeEqual(a: string, b: string): boolean {
  const enc = new TextEncoder();
  const x = enc.encode(a);
  const y = enc.encode(b);
  let diff = x.length ^ y.length;
  for (let i = 0; i < Math.max(x.length, y.length); i++) diff |= (x[i] ?? 0) ^ (y[i] ?? 0);
  return diff === 0;
}

function authorized(req: Request, env: Env): boolean {
  if (!env.API_KEY) return false;
  const h = req.headers.get("authorization") ?? "";
  const m = /^Bearer\s+(.+)$/i.exec(h);
  return !!m && safeEqual(m[1].trim(), env.API_KEY);
}

async function sync(req: Request, env: Env): Promise<Response> {
  let body: Record<string, unknown>;
  try {
    body = (await req.json()) as Record<string, unknown>;
  } catch {
    return json({ error: "Niepoprawny JSON" }, 400);
  }

  const since = Number(body.since ?? 0);
  if (!Number.isFinite(since) || since < 0) return json({ error: "Niepoprawne since" }, 400);

  const incoming = new Map<TableDef, unknown[]>();
  for (const t of TABLES) {
    const rows = body[t.json] ?? [];
    if (!Array.isArray(rows)) return json({ error: `${t.json} musi być tablicą` }, 400);
    if (rows.length > MAX_ROWS_PER_TABLE) return json({ error: `Za dużo wierszy w ${t.json}` }, 413);
    for (const r of rows) {
      if (typeof r !== "object" || r === null || typeof (r as { Id?: unknown }).Id !== "string")
        return json({ error: `Wiersz bez Id w ${t.json}` }, 400);
    }
    incoming.set(t, rows);
  }

  const anyIncoming = [...incoming.values()].some((r) => r.length > 0);
  const stmts: D1PreparedStatement[] = [];

  if (anyIncoming) {
    stmts.push(env.DB.prepare("UPDATE Seq SET V = V + 1 WHERE Id = 1"));
    for (const t of TABLES) {
      const rows = incoming.get(t)!;
      if (rows.length > 0) stmts.push(env.DB.prepare(upsertSql(t)).bind(JSON.stringify(rows)));
    }
  }

  const cursorIdx = stmts.length;
  stmts.push(env.DB.prepare("SELECT V FROM Seq WHERE Id = 1"));
  const selectIdx = stmts.length;
  for (const t of TABLES) {
    const ids = (incoming.get(t) as { Id: string }[]).map((r) => ({ Id: r.Id }));
    stmts.push(env.DB.prepare(selectSql(t)).bind(since, JSON.stringify(ids)));
  }

  const results = await env.DB.batch(stmts);
  const cursor = (results[cursorIdx].results[0] as { V: number }).V;

  const out: Record<string, unknown> = { cursor };
  TABLES.forEach((t, i) => (out[t.json] = results[selectIdx + i].results));
  return json(out);
}

/** Stan zleceń importu (jeden wiersz; tworzony, gdyby migracja schematu jeszcze nie przeszła). */
async function importStan(env: Env, importer: boolean): Promise<Record<string, unknown>> {
  const now = Date.now();
  const stmts = [env.DB.prepare("INSERT OR IGNORE INTO Importer (Id) VALUES (1)")];
  if (importer) stmts.push(env.DB.prepare("UPDATE Importer SET Widziany = ?1 WHERE Id = 1").bind(now));
  stmts.push(env.DB.prepare("SELECT Zlecono AS zlecono, Zakonczono AS zakonczono, Wynik AS wynik, Widziany AS widziany FROM Importer WHERE Id = 1"));
  const r = await env.DB.batch(stmts);
  return { ...(r[r.length - 1].results[0] as Record<string, unknown>), teraz: now };
}

async function importer(req: Request, env: Env, url: URL): Promise<Response> {
  if (url.pathname === "/api/import" && req.method === "GET")
    return json(await importStan(env, url.searchParams.get("importer") === "1"));
  if (url.pathname === "/api/import" && req.method === "POST") {
    await env.DB.batch([
      env.DB.prepare("INSERT OR IGNORE INTO Importer (Id) VALUES (1)"),
      env.DB.prepare("UPDATE Importer SET Zlecono = ?1 WHERE Id = 1").bind(Date.now()),
    ]);
    return json(await importStan(env, false));
  }
  if (url.pathname === "/api/import/wynik" && req.method === "POST") {
    const body = (await req.json().catch(() => ({}))) as { wynik?: unknown };
    const wynik = String(body.wynik ?? "").slice(0, 2000);
    const now = Date.now();
    await env.DB.batch([
      env.DB.prepare("INSERT OR IGNORE INTO Importer (Id) VALUES (1)"),
      env.DB.prepare("UPDATE Importer SET Zakonczono = ?1, Widziany = ?1, Wynik = ?2 WHERE Id = 1").bind(now, wynik),
    ]);
    return json(await importStan(env, false));
  }
  return json({ error: "Nie znaleziono" }, 404);
}

export default {
  async fetch(req: Request, env: Env): Promise<Response> {
    const url = new URL(req.url);

    if (url.pathname === "/api/health") return json({ ok: true });

    if (url.pathname === "/api/sync") {
      if (req.method !== "POST") return json({ error: "Użyj POST" }, 405);
      if (!authorized(req, env)) return json({ error: "Brak dostępu" }, 401);
      try {
        return await sync(req, env);
      } catch (e) {
        console.error(e);
        return json({ error: "Błąd serwera: " + (e instanceof Error ? e.message : String(e)) }, 500);
      }
    }

    if (url.pathname === "/api/import" || url.pathname === "/api/import/wynik") {
      if (!authorized(req, env)) return json({ error: "Brak dostępu" }, 401);
      try {
        return await importer(req, env, url);
      } catch (e) {
        console.error(e);
        return json({ error: "Błąd serwera: " + (e instanceof Error ? e.message : String(e)) }, 500);
      }
    }

    return json({ error: "Nie znaleziono" }, 404);
  },
} satisfies ExportedHandler<Env>;
