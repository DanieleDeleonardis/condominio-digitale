# Condominio Digitale

L'app privata del nostro condominio: avvisi, segnalazioni, chat e bacheca. Si installa sul telefono come un'app (PWA).

Tutto si configura dal telefono, con il browser.

## 1. Supabase: crea il database

1. Apri [supabase.com/dashboard](https://supabase.com/dashboard) → il tuo progetto (meglio con regione in Europa).
2. **SQL Editor** → **New query** → incolla tutto il contenuto di [`supabase/schema.sql`](supabase/schema.sql) → **Run**.
   Deve finire con "Success". Lo script si può rilanciare dopo ogni aggiornamento senza perdere i dati.
3. **Authentication → URL Configuration**:
   - *Site URL*: `https://danieledeleonardis.github.io/condominio-digitale/`
   - *Redirect URLs*: aggiungi `https://danieledeleonardis.github.io/condominio-digitale/**`
4. **Authentication → Sign In / Providers → Email**: lascia attivi *Enable email signup* e *Confirm email*.
5. (Facoltativo) **Authentication → Emails**: traduci in italiano i testi delle email di conferma e di recupero password.

## 2. Collega l'app a Supabase

1. Supabase → **Project Settings → API Keys**: copia la chiave **publishable** (o la *anon* se vedi solo le chiavi legacy)
   e l'URL del progetto (`https://xxxx.supabase.co`, in **Project Settings → Data API**).
2. Su GitHub apri [`src/CondominioDigitale/wwwroot/appsettings.json`](src/CondominioDigitale/wwwroot/appsettings.json),
   tocca la matita e incolla i due valori.

> ⚠️ Usa **solo** la chiave pubblica. La chiave `service_role` / `secret` non va mai nel codice né su GitHub.
> La chiave pubblica invece può stare in chiaro: la protezione dei dati la fanno le regole RLS del database.

## 3. GitHub Pages

1. Repository → **Settings → Pages** → *Source*: **GitHub Actions**.
2. GitHub Pages su un repository **privato** richiede un piano a pagamento (GitHub Pro).
   In alternativa rendi pubblico il repository: nel codice non ci sono segreti.
3. Ogni push su `main` pubblica l'app (scheda **Actions** per vedere l'avanzamento, ~3 minuti).
   L'indirizzo sarà `https://danieledeleonardis.github.io/condominio-digitale/`.

## 4. Diventa amministratore

1. Apri l'app, tocca **Iscriviti** e conferma l'email.
2. Supabase → SQL Editor: incolla [`supabase/primo-admin.sql`](supabase/primo-admin.sql), metti la tua email al posto
   di `LA-TUA-EMAIL@esempio.it` → **Run**.
3. Rientra nell'app: compare la scheda **Admin**.

## 5. Installa l'app sul telefono

- **Android (Chrome):** menu ⋮ → *Installa app* / *Aggiungi a schermata Home*.
- **iPhone (Safari):** pulsante Condividi → *Aggiungi alla schermata Home*.

Per invitare i vicini: **Admin → Invita i vicini** mostra il QR code dell'app con le istruzioni.
Tocca *Stampa* e appendi il foglio nell'androne, oppure *Condividi link* per mandarlo su WhatsApp.

Quando pubblichi una nuova versione, in alto compare "Nuova versione pronta — Aggiorna".

## Fasi

1. ✅ Base: iscrizione, approvazione, pannello inquilini
2. ✅ Avvisi e segnalazioni (con foto)
3. ✅ Chat (in tempo reale) e bacheca
4. ✅ Vita di palazzo: pacchi, calendario con turni, decisioni
5. Registro interventi (storico impianti)
6. Notifiche push e test con 2-3 vicini
