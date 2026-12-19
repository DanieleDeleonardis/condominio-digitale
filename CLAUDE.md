# Condominio Digitale — istruzioni per Claude

PWA privata per un condominio di 12 appartamenti su 3 piani. Interfaccia **tutta in italiano**, **mobile-first**.
Il proprietario (Daniele) è l'unico admin e sviluppa **solo dal telefono (Pixel)**: niente PC, niente build locali.
Analisi completa: https://claude.ai/artifact/L6gUHP8dfrrEAYcFz7qQNv

## Decisioni prese (non rimetterle in discussione senza che lo chieda)

- **Stack:** Blazor WebAssembly su .NET 10 (C#) + Supabase (auth, Postgres, realtime per la chat, storage foto).
- **Pubblicazione:** GitHub Actions (`.github/workflows/pubblica.yml`) compila e pubblica su GitHub Pages a ogni push su `main`.
- **Grafica:** minimal, mobile-first, ispirata a un'app bancaria pulita (vedi `wwwroot/css/app.css`): sfondo grigio chiarissimo,
  schede bianche senza ombre, un solo verde petrolio (`--verde`) con accento menta (`--menta`), un solo font
  (Plus Jakarta Sans, ospitato in `wwwroot/fonts`). Elementi tipici: "tessera" verde dell'inquilino (`Componenti/Tessera.razor`),
  azioni con icone in cerchi, elenchi a righe con avatar tondi, pillole menta, segmenti per i filtri, grafico ad anello
  (`Componenti/Ciambella.razor`), barra in basso con il pulsante verde "Segnala" (+) al centro. Icone SVG in `Componenti/Icona.razor`.
  Nessuna libreria UI esterna.
- **Ruoli:** `inquilino` e `admin`. Chi si iscrive (nome, email, piano, interno) resta `in_attesa` finché l'admin non approva.
  Stati: `in_attesa`, `attivo`, `disattivato` (trasloco).
- **Sicurezza:** i permessi sono applicati con **Row Level Security** in Supabase, non solo nascondendo pulsanti.
  Nel codice va **solo la chiave pubblica** (anon/publishable) in `wwwroot/appsettings.json`. **Mai la service_role.**
- **Privacy:** solo i dati necessari; informativa breve (`Pages/Privacy.razor`) accettata all'iscrizione;
  cancellazione dell'account dall'utente (Profilo) o dall'admin. L'email dei vicini non è leggibile (GRANT per colonna):
  la vede solo l'admin tramite `admin_elenco_utenti()`.
- **Funzioni:** avvisi con conferma di lettura; segnalazioni con foto e stati (ricevuta, presa in carico, tecnico chiamato,
  risolta); chat comune; bacheca tra vicini (con "mi piace": si vede a quali vicini interessa un annuncio); pannello admin (iscrizioni in attesa, inquilini, segnalazioni aperte, avvisi non letti).
- **Vita di palazzo (fase 4):** `Pages/Pacchi.razor` ("Oggi sono a casa" = tabella `presenze`; un vicino registra un pacco
  ritirato per un altro, il destinatario lo vede in Home e lo segna come preso); `Pages/Calendario.razor` + `EventoModulo.razor`
  (solo admin crea eventi: rifiuti, pulizie, scadenze, incontri; ripetizioni e turni a rotazione tra interni calcolati in
  `Servizi/Ricorrenze.cs`: la data k tocca a `turno[k % n]`); `Pages/Decisioni*.razor` (sondaggi consultivi, palesi o anonimi,
  voto modificabile finché aperti; i totali arrivano da `conteggio_voti()` anche per gli anonimi; "le decisioni valide si prendono in assemblea").
- **Punto forte:** "Succede anche a me" contro i doppioni, luoghi già pronti in "Segnala un problema",
  storico interventi per ogni impianto (utile in assemblea).
- **QR code:** **niente QR sugli impianti** (deciso dall'utente: per 12 appartamenti non servono adesivi).
  C'è un solo QR, quello per **entrare nell'app**: pagina admin `Pages/Admin/Invito.razor` (/admin/invito),
  foglio da stampare per l'androne. Il QR è generato in C# da `Servizi/CodiceQr.cs` (nessuna libreria)
  e disegnato in SVG da `Componenti/Qr.razor`. La colonna `impianti.codice` resta nello schema ma non è usata.

## Fasi

1. ✅ Base, iscrizione, approvazione, pannello inquilini
2. ✅ Avvisi e segnalazioni (con foto)
3. ✅ Chat (in tempo reale) e bacheca
4. ✅ Vita di palazzo: pacchi (chi è a casa, pacchi ritirati per un vicino), calendario con turni a rotazione, decisioni (sondaggi consultivi)
5. Registro interventi: storico impianti (pagina Impianti, interventi) — niente QR sugli impianti
6. Notifiche push e test con 2-3 vicini

## Struttura

```
supabase/schema.sql        schema completo: tabelle, RLS, funzioni admin, storage, realtime (rieseguibile)
supabase/primo-admin.sql   rende admin il primo utente
src/CondominioDigitale/
  Servizi/SupabaseClient.cs   client minimo su HttpClient: Auth (/auth/v1) e REST (/rest/v1, RPC)
  Servizi/Sessione.cs         utente collegato + profilo; gestisce i link email (#access_token=…)
  Servizi/ErroreSupabase.cs   traduce gli errori in italiano
  Servizi/UltimiVisti.cs      ultimo messaggio/annuncio visto (localStorage) per i pallini "nuovi"
  Servizi/Contatori.cs        numeri dei pallini (Home e barra in basso), aggiornati in tempo reale; avviato da MainLayout
  wwwroot/js/realtime.js      client minimo Supabase Realtime (Phoenix su WebSocket) + aiuti di scorrimento
  Modelli/Modelli.cs          classi C# delle tabelle (snake_case via Servizi/Json.cs)
  Layout/MainLayout.razor     pagine riservate: guardia accesso/approvazione, barra schede in basso
  Layout/PubblicoLayout.razor accesso, iscrizione, recupero password, privacy
  Pages/…                     pagine; Pages/Admin/… area admin (protetta anche lato DB)
  wwwroot/                    index.html, css, font, icone, manifest, service worker
```

## Regole per lavorare su questo progetto

- **Niente build locale per l'utente**: ogni modifica deve compilare in CI. Prima di consegnare, se possibile,
  esegui `dotnet build` / `dotnet publish -c Release` nel container.
- **Database:** ogni nuova tabella va aggiunta a `supabase/schema.sql` con RLS attiva e policy esplicite, in forma
  **rieseguibile** (`if not exists`, `drop policy if exists`, `create or replace`). Le funzioni di controllo sono
  `utente_attivo()` e `utente_admin()`. Le operazioni admin delicate passano da funzioni `security definer` che
  verificano `utente_admin()`. Se cambi lo schema, di' all'utente di rilanciare lo script nell'SQL Editor.
- Su `profili` i GRANT sono per colonna: nelle query elenca le colonne (`Profilo.Colonne`), non usare `select=*`.
- Testo dell'interfaccia, commenti e messaggi d'errore in italiano. Date formattate con `Servizi/Formato.cs`
  (`InvariantGlobalization` è attivo).
- Le istruzioni per l'utente devono essere eseguibili da telefono (GitHub web/app, dashboard Supabase nel browser).
- Supabase non permette di cancellare file dello storage via SQL: prima di eliminare un account l'app cancella
  le foto dell'utente con `SupabaseClient.EliminaFotoUtenteAsync` (bucket privato `foto`, percorsi `<id utente>/<file>`).
  Le foto si mostrano con URL firmati (`FirmaFileAsync`); il browser le riduce a 1600 px JPEG prima del caricamento.
- **Embedding PostgREST:** tra `avvisi`/`segnalazioni` e `profili` esistono due relazioni (autore e letture/conferme),
  quindi l'autore va incorporato indicando la chiave: `autore:profili!avvisi_autore_id_fkey(...)`,
  `autore:profili!segnalazioni_autore_id_fkey(...)`. I conteggi si chiedono così: `conferme:segnalazioni_conferme(count)`.
- Lo stato di una segnalazione si cambia inserendo una riga in `segnalazioni_aggiornamenti` (un trigger aggiorna
  `segnalazioni.stato`): è anche la cronologia mostrata agli inquilini.
- Le query nuove vanno provate contro un vero PostgREST (nel container: PostgreSQL + stub di `auth`/`storage` +
  binario `postgrest`), non solo con dati simulati.
- **Realtime (chat):** `wwwroot/js/realtime.js` apre il WebSocket `/realtime/v1/websocket` con la chiave pubblica e
  si iscrive a `postgres_changes` passando il token dell'utente (il server applica le RLS). Su un INSERT la pagina
  ricarica i messaggi con `id > ultimo` (così ha anche l'autore incorporato); su un DELETE toglie l'id.
  Se il realtime non è collegato, la chat si aggiorna ogni 20 secondi. Il token viene rinnovato e ripassato al canale.
  Una tabella nuova da ascoltare va aggiunta alla pubblicazione `supabase_realtime` in `schema.sql`.
- **Pallini:** `Contatori` apre un solo canale realtime su avvisi, messaggi, annunci, segnalazioni, pacchi, sondaggi ed eventi e ricalcola i
  conteggi (raggruppando gli eventi ravvicinati); senza realtime ricalcola ogni 20 s, le iscrizioni in attesa ogni minuto.
  Dopo un'azione che cambia un conteggio (conferma lettura, approvazione…) chiama `Contatori.Pianifica()`.
- `messaggi` ha una sola relazione con `profili`: l'autore si incorpora con `autore:profili(nome,piano,interno)`.
  `annunci` ne ha due (autore e `annunci_mi_piace`): `autore:profili!annunci_autore_id_fkey(...)`,
  conteggio con `mi_piace:annunci_mi_piace(count)`. Un autore disattivato non è leggibile (RLS su profili): mostrare "Ex vicino".
- `pacchi` ha due relazioni con `profili`: `destinatario:profili!pacchi_destinatario_id_fkey(...)`, `custode:profili!pacchi_custode_id_fkey(...)`.
  `sondaggi` ne ha due (autore e, tramite `voti`, i votanti): `autore:profili!sondaggi_autore_id_fkey(...)`.
  Su `presenze`, `pacchi`, `sondaggi`, `voti` i permessi UPDATE sono per colonna (`consegnato_il`, `chiuso`, `opzione`).
- GitHub Pages: in `index.html` la base resta `<base href="/" />`; il workflow la sostituisce con `/<nome-repo>/`
  e ricalcola l'impronta di `index.html` in `service-worker-assets.js`. Se cambi il tag `<base>`, aggiorna anche il workflow.
