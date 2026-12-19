-- =====================================================================
--  CONDOMINIO DIGITALE — schema del database Supabase
-- ---------------------------------------------------------------------
--  Come usarlo (anche dal telefono):
--    1. Supabase → il tuo progetto → SQL Editor → "New query"
--    2. Incolla TUTTO questo file e premi "Run"
--  Lo script è rieseguibile: puoi lanciarlo di nuovo dopo un
--  aggiornamento senza perdere i dati.
--
--  Principio: ogni permesso è applicato qui, con Row Level Security.
--  L'app nasconde i pulsanti, ma è il database a dire l'ultima parola.
--    • in_attesa / disattivato  → vede solo il proprio profilo
--    • inquilino attivo         → legge e scrive ciò che gli spetta
--    • admin attivo             → gestisce tutto
-- =====================================================================


-- ---------------------------------------------------------------------
-- 1. TIPI
-- ---------------------------------------------------------------------
do $$ begin
  create type public.stato_utente as enum ('in_attesa', 'attivo', 'disattivato');
exception when duplicate_object then null; end $$;

do $$ begin
  create type public.ruolo_utente as enum ('inquilino', 'admin');
exception when duplicate_object then null; end $$;

do $$ begin
  create type public.stato_segnalazione as enum ('ricevuta', 'presa_in_carico', 'tecnico_chiamato', 'risolta');
exception when duplicate_object then null; end $$;


-- ---------------------------------------------------------------------
-- 2. PROFILI (uno per ogni account, creato in automatico all'iscrizione)
-- ---------------------------------------------------------------------
create table if not exists public.profili (
  id                   uuid primary key references auth.users (id) on delete cascade,
  nome                 text not null check (char_length(nome) between 2 and 60),
  email                text not null,
  piano                smallint not null check (piano between 0 and 3),
  interno              text not null check (char_length(interno) between 1 and 10),
  ruolo                public.ruolo_utente not null default 'inquilino',
  stato                public.stato_utente not null default 'in_attesa',
  privacy_accettata_il timestamptz not null default now(),
  creato_il            timestamptz not null default now(),
  approvato_il         timestamptz,
  approvato_da         uuid references public.profili (id) on delete set null
);

create index if not exists profili_stato_idx on public.profili (stato);


-- ---------------------------------------------------------------------
-- 3. FUNZIONI DI CONTROLLO (usate da tutte le regole RLS)
--    security definer: leggono "profili" senza ricadere nelle sue RLS.
-- ---------------------------------------------------------------------
create or replace function public.utente_attivo()
returns boolean
language sql stable security definer set search_path = ''
as $$
  select exists (
    select 1 from public.profili
    where id = auth.uid() and stato = 'attivo'
  );
$$;

create or replace function public.utente_admin()
returns boolean
language sql stable security definer set search_path = ''
as $$
  select exists (
    select 1 from public.profili
    where id = auth.uid() and stato = 'attivo' and ruolo = 'admin'
  );
$$;


-- ---------------------------------------------------------------------
-- 4. CREAZIONE AUTOMATICA DEL PROFILO ALL'ISCRIZIONE
--    I dati arrivano dai metadati del signup (nome, piano, interno).
--    Ruolo e stato NON si leggono dai metadati: si parte sempre da
--    "inquilino" + "in_attesa".
-- ---------------------------------------------------------------------
create or replace function public.crea_profilo_nuovo_utente()
returns trigger
language plpgsql security definer set search_path = ''
as $$
declare
  v_piano smallint;
begin
  begin
    v_piano := (new.raw_user_meta_data ->> 'piano')::smallint;
  exception when others then
    v_piano := null;
  end;
  if v_piano is null or v_piano not between 0 and 3 then
    v_piano := 0;
  end if;

  insert into public.profili (id, nome, email, piano, interno)
  values (
    new.id,
    coalesce(nullif(left(trim(new.raw_user_meta_data ->> 'nome'), 60), ''), split_part(new.email, '@', 1)),
    new.email,
    v_piano,
    coalesce(nullif(left(trim(new.raw_user_meta_data ->> 'interno'), 10), ''), '?')
  )
  on conflict (id) do nothing;
  return new;
end;
$$;

drop trigger if exists al_signup_crea_profilo on auth.users;
create trigger al_signup_crea_profilo
  after insert on auth.users
  for each row execute function public.crea_profilo_nuovo_utente();

-- Se l'utente cambia email, la copia nel profilo resta allineata.
create or replace function public.allinea_email_profilo()
returns trigger
language plpgsql security definer set search_path = ''
as $$
begin
  update public.profili set email = new.email where id = new.id;
  return new;
end;
$$;

drop trigger if exists al_cambio_email on auth.users;
create trigger al_cambio_email
  after update of email on auth.users
  for each row when (old.email is distinct from new.email)
  execute function public.allinea_email_profilo();


-- ---------------------------------------------------------------------
-- 5. IMPIANTI (ascensore, cancello, garage...: uno per ogni QR code)
-- ---------------------------------------------------------------------
create table if not exists public.impianti (
  id          bigint generated always as identity primary key,
  nome        text not null check (char_length(nome) between 2 and 60),
  descrizione text check (char_length(descrizione) <= 300),
  codice      text not null unique default replace(gen_random_uuid()::text, '-', ''),
  attivo      boolean not null default true,
  creato_il   timestamptz not null default now()
);


-- ---------------------------------------------------------------------
-- 6. AVVISI E CONFERME DI LETTURA
-- ---------------------------------------------------------------------
create table if not exists public.avvisi (
  id            bigint generated always as identity primary key,
  titolo        text not null check (char_length(titolo) between 3 and 120),
  testo         text not null check (char_length(testo) between 1 and 5000),
  in_evidenza   boolean not null default false,
  autore_id     uuid default auth.uid() references public.profili (id) on delete set null,
  creato_il     timestamptz not null default now(),
  aggiornato_il timestamptz not null default now()
);

create index if not exists avvisi_creato_idx on public.avvisi (creato_il desc);

create table if not exists public.avvisi_letture (
  avviso_id bigint not null references public.avvisi (id) on delete cascade,
  utente_id uuid   not null default auth.uid() references public.profili (id) on delete cascade,
  letto_il  timestamptz not null default now(),
  primary key (avviso_id, utente_id)
);


-- ---------------------------------------------------------------------
-- 7. SEGNALAZIONI, "SUCCEDE ANCHE A ME", FOTO, AGGIORNAMENTI DI STATO
-- ---------------------------------------------------------------------
create table if not exists public.segnalazioni (
  id            bigint generated always as identity primary key,
  titolo        text not null check (char_length(titolo) between 3 and 120),
  descrizione   text check (char_length(descrizione) <= 2000),
  impianto_id   bigint references public.impianti (id) on delete set null,
  luogo         text check (char_length(luogo) <= 80),
  stato         public.stato_segnalazione not null default 'ricevuta',
  autore_id     uuid default auth.uid() references public.profili (id) on delete set null,
  creato_il     timestamptz not null default now(),
  aggiornato_il timestamptz not null default now(),
  risolta_il    timestamptz
);

create index if not exists segnalazioni_stato_idx    on public.segnalazioni (stato);
create index if not exists segnalazioni_impianto_idx on public.segnalazioni (impianto_id);

create table if not exists public.segnalazioni_conferme (
  segnalazione_id bigint not null references public.segnalazioni (id) on delete cascade,
  utente_id       uuid   not null default auth.uid() references public.profili (id) on delete cascade,
  creato_il       timestamptz not null default now(),
  primary key (segnalazione_id, utente_id)
);

create table if not exists public.segnalazioni_foto (
  id              bigint generated always as identity primary key,
  segnalazione_id bigint not null references public.segnalazioni (id) on delete cascade,
  percorso        text not null unique,          -- percorso nel bucket "foto"
  caricata_da     uuid default auth.uid() references public.profili (id) on delete set null,
  creato_il       timestamptz not null default now()
);

-- Cronologia della segnalazione: ogni riga è un cambio di stato con nota.
-- Inserire una riga qui aggiorna lo stato della segnalazione (trigger sotto).
create table if not exists public.segnalazioni_aggiornamenti (
  id              bigint generated always as identity primary key,
  segnalazione_id bigint not null references public.segnalazioni (id) on delete cascade,
  stato           public.stato_segnalazione not null,
  nota            text check (char_length(nota) <= 1000),
  autore_id       uuid default auth.uid() references public.profili (id) on delete set null,
  creato_il       timestamptz not null default now()
);

create index if not exists segn_agg_segnalazione_idx on public.segnalazioni_aggiornamenti (segnalazione_id);

create or replace function public.applica_aggiornamento_segnalazione()
returns trigger
language plpgsql security definer set search_path = ''
as $$
begin
  update public.segnalazioni
     set stato         = new.stato,
         aggiornato_il = now(),
         risolta_il    = case when new.stato = 'risolta' then now() else null end
   where id = new.segnalazione_id;
  return new;
end;
$$;

drop trigger if exists dopo_aggiornamento_segnalazione on public.segnalazioni_aggiornamenti;
create trigger dopo_aggiornamento_segnalazione
  after insert on public.segnalazioni_aggiornamenti
  for each row execute function public.applica_aggiornamento_segnalazione();

-- Alla creazione la cronologia parte con "ricevuta".
create or replace function public.prima_riga_cronologia()
returns trigger
language plpgsql security definer set search_path = ''
as $$
begin
  insert into public.segnalazioni_aggiornamenti (segnalazione_id, stato, autore_id)
  values (new.id, 'ricevuta', new.autore_id);
  return new;
end;
$$;

drop trigger if exists dopo_nuova_segnalazione on public.segnalazioni;
create trigger dopo_nuova_segnalazione
  after insert on public.segnalazioni
  for each row execute function public.prima_riga_cronologia();


-- ---------------------------------------------------------------------
-- 8. INTERVENTI (storico manutenzioni di ogni impianto)
-- ---------------------------------------------------------------------
create table if not exists public.interventi (
  id              bigint generated always as identity primary key,
  impianto_id     bigint not null references public.impianti (id) on delete cascade,
  segnalazione_id bigint references public.segnalazioni (id) on delete set null,
  data            date not null default current_date,
  eseguito_da     text check (char_length(eseguito_da) <= 100),   -- ditta o tecnico
  descrizione     text not null check (char_length(descrizione) between 3 and 2000),
  creato_da       uuid default auth.uid() references public.profili (id) on delete set null,
  creato_il       timestamptz not null default now()
);

create index if not exists interventi_impianto_idx on public.interventi (impianto_id, data desc);


-- ---------------------------------------------------------------------
-- 9. CHAT COMUNE
-- ---------------------------------------------------------------------
create table if not exists public.messaggi (
  id        bigint generated always as identity primary key,
  autore_id uuid default auth.uid() references public.profili (id) on delete cascade,
  testo     text not null check (char_length(testo) between 1 and 2000),
  creato_il timestamptz not null default now()
);

create index if not exists messaggi_creato_idx on public.messaggi (creato_il desc);


-- ---------------------------------------------------------------------
-- 10. BACHECA TRA VICINI
-- ---------------------------------------------------------------------
create table if not exists public.annunci (
  id            bigint generated always as identity primary key,
  autore_id     uuid default auth.uid() references public.profili (id) on delete cascade,
  categoria     text not null default 'altro' check (categoria in ('regalo', 'cerco', 'offro', 'prestito', 'altro')),
  titolo        text not null check (char_length(titolo) between 3 and 120),
  testo         text check (char_length(testo) <= 2000),
  creato_il     timestamptz not null default now(),
  aggiornato_il timestamptz not null default now()
);


-- "Mi piace" agli annunci: si vede a quali vicini interessa, poi ci si scrive in chat o si bussa.
create table if not exists public.annunci_mi_piace (
  annuncio_id bigint not null references public.annunci (id) on delete cascade,
  utente_id   uuid   not null default auth.uid() references public.profili (id) on delete cascade,
  creato_il   timestamptz not null default now(),
  primary key (annuncio_id, utente_id)
);


-- ---------------------------------------------------------------------
-- 10.1 PACCHI TRA VICINI: "Oggi sono a casa" e "Ho ritirato il tuo pacco"
-- ---------------------------------------------------------------------
create table if not exists public.presenze (
  utente_id uuid not null default auth.uid() references public.profili (id) on delete cascade,
  giorno    date not null,            -- la data del telefono (ora italiana)
  primary key (utente_id, giorno)
);

create table if not exists public.pacchi (
  id              bigint generated always as identity primary key,
  destinatario_id uuid not null references public.profili (id) on delete cascade,
  custode_id      uuid not null default auth.uid() references public.profili (id) on delete cascade,
  nota            text check (char_length(nota) <= 200),
  creato_il       timestamptz not null default now(),
  consegnato_il   timestamptz,
  check (destinatario_id <> custode_id)
);

create index if not exists pacchi_aperti_idx on public.pacchi (destinatario_id) where consegnato_il is null;


-- ---------------------------------------------------------------------
-- 10.2 CALENDARIO E TURNI (rifiuti, pulizie, scadenze, incontri)
--      Le ripetizioni e il turno di ogni data li calcola l'app:
--      la data numero k tocca a turno[k % numero di interni].
-- ---------------------------------------------------------------------
create table if not exists public.eventi (
  id        bigint generated always as identity primary key,
  titolo    text not null check (char_length(titolo) between 2 and 80),
  categoria text not null default 'altro' check (categoria in ('rifiuti', 'pulizie', 'scadenza', 'incontro', 'altro')),
  giorno    date not null,
  ora       text check (ora ~ '^([01][0-9]|2[0-3]):[0-5][0-9]$'),
  ripeti    text not null default 'mai' check (ripeti in ('mai', 'settimana', 'due_settimane', 'mese')),
  fino_al   date,
  nota      text check (char_length(nota) <= 500),
  turno     text[] check (turno is null or cardinality(turno) between 1 and 30),
  autore_id uuid default auth.uid() references public.profili (id) on delete set null,
  creato_il timestamptz not null default now()
);


-- ---------------------------------------------------------------------
-- 10.3 DECISIONI: sondaggi consultivi tra vicini (le delibere valide
--      restano quelle dell'assemblea). Un voto a persona, modificabile
--      finché il sondaggio è aperto. Se anonimo, nessuno vede chi ha votato cosa.
-- ---------------------------------------------------------------------
create table if not exists public.sondaggi (
  id        bigint generated always as identity primary key,
  autore_id uuid default auth.uid() references public.profili (id) on delete set null,
  domanda   text not null check (char_length(domanda) between 5 and 200),
  dettagli  text check (char_length(dettagli) <= 2000),
  opzioni   text[] not null check (cardinality(opzioni) between 2 and 6),
  anonimo   boolean not null default false,
  chiude_il timestamptz,
  chiuso    boolean not null default false,
  creato_il timestamptz not null default now()
);

create table if not exists public.voti (
  sondaggio_id bigint not null references public.sondaggi (id) on delete cascade,
  utente_id    uuid   not null default auth.uid() references public.profili (id) on delete cascade,
  opzione      smallint not null check (opzione >= 0),
  creato_il    timestamptz not null default now(),
  primary key (sondaggio_id, utente_id)
);

-- Si può votare? (sondaggio aperto e opzione esistente). Usata dalle regole RLS sui voti.
create or replace function public.voto_valido(p_sondaggio bigint, p_opzione smallint)
returns boolean
language sql stable security definer set search_path = ''
as $$
  select exists (
    select 1 from public.sondaggi s
    where s.id = p_sondaggio
      and not s.chiuso
      and (s.chiude_il is null or s.chiude_il > now())
      and p_opzione < cardinality(s.opzioni)
  );
$$;

-- I voti di un sondaggio palese sono visibili; di uno anonimo solo i propri.
create or replace function public.sondaggio_palese(p_sondaggio bigint)
returns boolean
language sql stable security definer set search_path = ''
as $$
  select exists (select 1 from public.sondaggi where id = p_sondaggio and not anonimo);
$$;


-- ---------------------------------------------------------------------
-- 11. ISCRIZIONI ALLE NOTIFICHE PUSH (fase 6)
-- ---------------------------------------------------------------------
create table if not exists public.notifiche_iscrizioni (
  id        bigint generated always as identity primary key,
  utente_id uuid not null default auth.uid() references public.profili (id) on delete cascade,
  endpoint  text not null unique,
  p256dh    text not null,
  auth      text not null,
  creato_il timestamptz not null default now()
);


-- ---------------------------------------------------------------------
-- 12. "aggiornato_il" automatico
-- ---------------------------------------------------------------------
create or replace function public.tocca_aggiornato_il()
returns trigger
language plpgsql set search_path = ''
as $$
begin
  new.aggiornato_il := now();
  return new;
end;
$$;

drop trigger if exists avvisi_aggiornato on public.avvisi;
create trigger avvisi_aggiornato before update on public.avvisi
  for each row execute function public.tocca_aggiornato_il();

drop trigger if exists annunci_aggiornato on public.annunci;
create trigger annunci_aggiornato before update on public.annunci
  for each row execute function public.tocca_aggiornato_il();


-- =====================================================================
-- 13. PERMESSI DI BASE (GRANT)
--     anon = visitatore non autenticato: nessun accesso alle tabelle.
--     Sui profili i permessi sono per colonna: l'email non è leggibile
--     dai vicini, ruolo e stato si cambiano solo con le funzioni admin.
-- =====================================================================
revoke all on all tables in schema public from anon;
revoke all on all sequences in schema public from anon;

revoke all on public.profili from authenticated;
grant select (id, nome, piano, interno, ruolo, stato, creato_il, approvato_il)
  on public.profili to authenticated;
grant update (nome, piano, interno) on public.profili to authenticated;

grant select, insert, update, delete on
  public.impianti, public.avvisi, public.avvisi_letture,
  public.segnalazioni, public.segnalazioni_conferme, public.segnalazioni_foto,
  public.segnalazioni_aggiornamenti, public.interventi,
  public.messaggi, public.annunci, public.annunci_mi_piace, public.notifiche_iscrizioni,
  public.eventi
  to authenticated;

-- Fase 4: dove si può cambiare solo una colonna, il permesso è per colonna.
revoke all on public.presenze, public.pacchi, public.sondaggi, public.voti from authenticated;
grant select, insert, delete on public.presenze, public.pacchi, public.sondaggi, public.voti to authenticated;
grant update (consegnato_il) on public.pacchi to authenticated;
grant update (chiuso) on public.sondaggi to authenticated;
grant update (opzione) on public.voti to authenticated;


-- =====================================================================
-- 14. ROW LEVEL SECURITY
-- =====================================================================
alter table public.profili                    enable row level security;
alter table public.impianti                   enable row level security;
alter table public.avvisi                     enable row level security;
alter table public.avvisi_letture             enable row level security;
alter table public.segnalazioni               enable row level security;
alter table public.segnalazioni_conferme      enable row level security;
alter table public.segnalazioni_foto          enable row level security;
alter table public.segnalazioni_aggiornamenti enable row level security;
alter table public.interventi                 enable row level security;
alter table public.messaggi                   enable row level security;
alter table public.annunci                    enable row level security;
alter table public.annunci_mi_piace           enable row level security;
alter table public.presenze                   enable row level security;
alter table public.pacchi                     enable row level security;
alter table public.eventi                     enable row level security;
alter table public.sondaggi                   enable row level security;
alter table public.voti                       enable row level security;
alter table public.notifiche_iscrizioni       enable row level security;

-- PROFILI ---------------------------------------------------------------
-- Ognuno vede sempre il proprio profilo (anche se in attesa);
-- gli attivi vedono i vicini attivi; l'admin vede tutti.
drop policy if exists profili_select on public.profili;
create policy profili_select on public.profili for select to authenticated
  using (
    id = (select auth.uid())
    or (stato = 'attivo' and (select public.utente_attivo()))
    or (select public.utente_admin())
  );

-- Modifica di nome/piano/interno: sé stessi o l'admin (colonne limitate dai GRANT).
drop policy if exists profili_update on public.profili;
create policy profili_update on public.profili for update to authenticated
  using (id = (select auth.uid()) or (select public.utente_admin()))
  with check (id = (select auth.uid()) or (select public.utente_admin()));
-- Niente policy di INSERT/DELETE: le fanno il trigger di iscrizione e le funzioni.

-- IMPIANTI --------------------------------------------------------------
drop policy if exists impianti_select on public.impianti;
create policy impianti_select on public.impianti for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists impianti_admin on public.impianti;
create policy impianti_admin on public.impianti for all to authenticated
  using ((select public.utente_admin())) with check ((select public.utente_admin()));

-- AVVISI ----------------------------------------------------------------
drop policy if exists avvisi_select on public.avvisi;
create policy avvisi_select on public.avvisi for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists avvisi_admin on public.avvisi;
create policy avvisi_admin on public.avvisi for all to authenticated
  using ((select public.utente_admin())) with check ((select public.utente_admin()));

-- AVVISI_LETTURE: ognuno vede e registra solo le proprie, l'admin vede tutte.
drop policy if exists letture_select on public.avvisi_letture;
create policy letture_select on public.avvisi_letture for select to authenticated
  using (
    (utente_id = (select auth.uid()) and (select public.utente_attivo()))
    or (select public.utente_admin())
  );

drop policy if exists letture_insert on public.avvisi_letture;
create policy letture_insert on public.avvisi_letture for insert to authenticated
  with check (utente_id = (select auth.uid()) and (select public.utente_attivo()));

-- SEGNALAZIONI ----------------------------------------------------------
-- Tutti gli attivi le vedono (serve a evitare i doppioni).
drop policy if exists segnalazioni_select on public.segnalazioni;
create policy segnalazioni_select on public.segnalazioni for select to authenticated
  using ((select public.utente_attivo()));

-- Un inquilino attivo apre segnalazioni a proprio nome, sempre nello stato "ricevuta".
drop policy if exists segnalazioni_insert on public.segnalazioni;
create policy segnalazioni_insert on public.segnalazioni for insert to authenticated
  with check (
    autore_id = (select auth.uid())
    and stato = 'ricevuta'
    and (select public.utente_attivo())
  );

drop policy if exists segnalazioni_update_admin on public.segnalazioni;
create policy segnalazioni_update_admin on public.segnalazioni for update to authenticated
  using ((select public.utente_admin())) with check ((select public.utente_admin()));

drop policy if exists segnalazioni_delete_admin on public.segnalazioni;
create policy segnalazioni_delete_admin on public.segnalazioni for delete to authenticated
  using ((select public.utente_admin()));

-- "SUCCEDE ANCHE A ME"
drop policy if exists conferme_select on public.segnalazioni_conferme;
create policy conferme_select on public.segnalazioni_conferme for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists conferme_insert on public.segnalazioni_conferme;
create policy conferme_insert on public.segnalazioni_conferme for insert to authenticated
  with check (utente_id = (select auth.uid()) and (select public.utente_attivo()));

drop policy if exists conferme_delete on public.segnalazioni_conferme;
create policy conferme_delete on public.segnalazioni_conferme for delete to authenticated
  using (utente_id = (select auth.uid()) or (select public.utente_admin()));

-- FOTO DELLE SEGNALAZIONI: le aggiunge l'autore della segnalazione o l'admin.
drop policy if exists foto_select on public.segnalazioni_foto;
create policy foto_select on public.segnalazioni_foto for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists foto_insert on public.segnalazioni_foto;
create policy foto_insert on public.segnalazioni_foto for insert to authenticated
  with check (
    caricata_da = (select auth.uid())
    and (select public.utente_attivo())
    and split_part(percorso, '/', 1) = (select auth.uid())::text
    and (
      exists (select 1 from public.segnalazioni s
              where s.id = segnalazione_id and s.autore_id = (select auth.uid()))
      or (select public.utente_admin())
    )
  );

drop policy if exists foto_delete on public.segnalazioni_foto;
create policy foto_delete on public.segnalazioni_foto for delete to authenticated
  using (caricata_da = (select auth.uid()) or (select public.utente_admin()));

-- CRONOLOGIA: la leggono tutti gli attivi, la scrive solo l'admin.
drop policy if exists agg_select on public.segnalazioni_aggiornamenti;
create policy agg_select on public.segnalazioni_aggiornamenti for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists agg_admin on public.segnalazioni_aggiornamenti;
create policy agg_admin on public.segnalazioni_aggiornamenti for all to authenticated
  using ((select public.utente_admin())) with check ((select public.utente_admin()));

-- INTERVENTI ------------------------------------------------------------
drop policy if exists interventi_select on public.interventi;
create policy interventi_select on public.interventi for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists interventi_admin on public.interventi;
create policy interventi_admin on public.interventi for all to authenticated
  using ((select public.utente_admin())) with check ((select public.utente_admin()));

-- CHAT ------------------------------------------------------------------
drop policy if exists messaggi_select on public.messaggi;
create policy messaggi_select on public.messaggi for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists messaggi_insert on public.messaggi;
create policy messaggi_insert on public.messaggi for insert to authenticated
  with check (autore_id = (select auth.uid()) and (select public.utente_attivo()));

-- Si cancella il proprio messaggio; l'admin modera tutto.
drop policy if exists messaggi_delete on public.messaggi;
create policy messaggi_delete on public.messaggi for delete to authenticated
  using (
    (autore_id = (select auth.uid()) and (select public.utente_attivo()))
    or (select public.utente_admin())
  );

-- BACHECA ---------------------------------------------------------------
drop policy if exists annunci_select on public.annunci;
create policy annunci_select on public.annunci for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists annunci_insert on public.annunci;
create policy annunci_insert on public.annunci for insert to authenticated
  with check (autore_id = (select auth.uid()) and (select public.utente_attivo()));

drop policy if exists annunci_update on public.annunci;
create policy annunci_update on public.annunci for update to authenticated
  using (autore_id = (select auth.uid()) and (select public.utente_attivo()))
  with check (autore_id = (select auth.uid()));

drop policy if exists annunci_delete on public.annunci;
create policy annunci_delete on public.annunci for delete to authenticated
  using (
    (autore_id = (select auth.uid()) and (select public.utente_attivo()))
    or (select public.utente_admin())
  );

-- Mi piace: li vedono tutti i vicini attivi; ognuno mette o toglie solo il proprio.
drop policy if exists mi_piace_select on public.annunci_mi_piace;
create policy mi_piace_select on public.annunci_mi_piace for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists mi_piace_insert on public.annunci_mi_piace;
create policy mi_piace_insert on public.annunci_mi_piace for insert to authenticated
  with check (utente_id = (select auth.uid()) and (select public.utente_attivo()));

drop policy if exists mi_piace_delete on public.annunci_mi_piace;
create policy mi_piace_delete on public.annunci_mi_piace for delete to authenticated
  using (utente_id = (select auth.uid()) or (select public.utente_admin()));

-- NOTIFICHE PUSH: ognuno gestisce solo le proprie iscrizioni.
drop policy if exists notifiche_proprie on public.notifiche_iscrizioni;
create policy notifiche_proprie on public.notifiche_iscrizioni for all to authenticated
  using (utente_id = (select auth.uid()))
  with check (utente_id = (select auth.uid()) and (select public.utente_attivo()));


-- PRESENZE ("Oggi sono a casa") -------------------------------------------
drop policy if exists presenze_select on public.presenze;
create policy presenze_select on public.presenze for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists presenze_insert on public.presenze;
create policy presenze_insert on public.presenze for insert to authenticated
  with check (utente_id = (select auth.uid()) and (select public.utente_attivo()));

drop policy if exists presenze_delete on public.presenze;
create policy presenze_delete on public.presenze for delete to authenticated
  using (utente_id = (select auth.uid()));

-- PACCHI: li vedono solo chi li custodisce, il destinatario e l'admin -----
drop policy if exists pacchi_select on public.pacchi;
create policy pacchi_select on public.pacchi for select to authenticated
  using (
    ((select public.utente_attivo()) and (custode_id = (select auth.uid()) or destinatario_id = (select auth.uid())))
    or (select public.utente_admin())
  );

drop policy if exists pacchi_insert on public.pacchi;
create policy pacchi_insert on public.pacchi for insert to authenticated
  with check (
    custode_id = (select auth.uid()) and (select public.utente_attivo())
    and exists (select 1 from public.profili p where p.id = destinatario_id and p.stato = 'attivo')
  );

-- "Consegnato": lo segna il destinatario o chi custodisce il pacco (solo la colonna consegnato_il).
drop policy if exists pacchi_update on public.pacchi;
create policy pacchi_update on public.pacchi for update to authenticated
  using ((select public.utente_attivo()) and (custode_id = (select auth.uid()) or destinatario_id = (select auth.uid())))
  with check (custode_id = (select auth.uid()) or destinatario_id = (select auth.uid()));

drop policy if exists pacchi_delete on public.pacchi;
create policy pacchi_delete on public.pacchi for delete to authenticated
  using (custode_id = (select auth.uid()) or (select public.utente_admin()));

-- CALENDARIO: lo leggono tutti i vicini attivi, lo gestisce l'admin -------
drop policy if exists eventi_select on public.eventi;
create policy eventi_select on public.eventi for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists eventi_admin on public.eventi;
create policy eventi_admin on public.eventi for all to authenticated
  using ((select public.utente_admin())) with check ((select public.utente_admin()));

-- DECISIONI ---------------------------------------------------------------
drop policy if exists sondaggi_select on public.sondaggi;
create policy sondaggi_select on public.sondaggi for select to authenticated
  using ((select public.utente_attivo()));

drop policy if exists sondaggi_insert on public.sondaggi;
create policy sondaggi_insert on public.sondaggi for insert to authenticated
  with check (autore_id = (select auth.uid()) and (select public.utente_attivo()) and not chiuso);

-- Chiudere un sondaggio (unica colonna modificabile): l'autore o l'admin.
drop policy if exists sondaggi_update on public.sondaggi;
create policy sondaggi_update on public.sondaggi for update to authenticated
  using (((select public.utente_attivo()) and autore_id = (select auth.uid())) or (select public.utente_admin()));

drop policy if exists sondaggi_delete on public.sondaggi;
create policy sondaggi_delete on public.sondaggi for delete to authenticated
  using (((select public.utente_attivo()) and autore_id = (select auth.uid())) or (select public.utente_admin()));

drop policy if exists voti_select on public.voti;
create policy voti_select on public.voti for select to authenticated
  using (
    utente_id = (select auth.uid())
    or ((select public.utente_attivo()) and public.sondaggio_palese(sondaggio_id))
  );

drop policy if exists voti_insert on public.voti;
create policy voti_insert on public.voti for insert to authenticated
  with check (
    utente_id = (select auth.uid()) and (select public.utente_attivo())
    and public.voto_valido(sondaggio_id, opzione)
  );

drop policy if exists voti_update on public.voti;
create policy voti_update on public.voti for update to authenticated
  using (utente_id = (select auth.uid()) and (select public.utente_attivo()))
  with check (utente_id = (select auth.uid()) and public.voto_valido(sondaggio_id, opzione));

drop policy if exists voti_delete on public.voti;
create policy voti_delete on public.voti for delete to authenticated
  using (utente_id = (select auth.uid()) and public.voto_valido(sondaggio_id, 0::smallint));


-- =====================================================================
-- 15. FUNZIONI DELL'ADMIN (chiamate dall'app via RPC)
--     Ognuna verifica da sola che chi chiama sia admin.
-- =====================================================================

-- Elenco completo degli utenti, email compresa (solo admin).
create or replace function public.admin_elenco_utenti()
returns table (
  id uuid, nome text, email text, piano smallint, interno text,
  ruolo public.ruolo_utente, stato public.stato_utente,
  creato_il timestamptz, approvato_il timestamptz
)
language plpgsql stable security definer set search_path = ''
as $$
begin
  if not public.utente_admin() then
    raise exception 'Operazione riservata all''amministratore' using errcode = '42501';
  end if;
  return query
    select p.id, p.nome, p.email, p.piano, p.interno, p.ruolo, p.stato, p.creato_il, p.approvato_il
      from public.profili p
     order by p.piano, p.interno, p.nome;
end;
$$;

-- Approva, disattiva o riattiva un utente.
create or replace function public.admin_imposta_stato(p_utente uuid, p_stato public.stato_utente)
returns void
language plpgsql security definer set search_path = ''
as $$
begin
  if not public.utente_admin() then
    raise exception 'Operazione riservata all''amministratore' using errcode = '42501';
  end if;
  if p_utente = auth.uid() and p_stato <> 'attivo' then
    raise exception 'Non puoi disattivare il tuo stesso account' using errcode = '42501';
  end if;

  update public.profili
     set stato        = p_stato,
         approvato_il = case when p_stato = 'attivo' and approvato_il is null then now() else approvato_il end,
         approvato_da = case when p_stato = 'attivo' and approvato_da is null then auth.uid() else approvato_da end
   where id = p_utente;

  if not found then
    raise exception 'Utente non trovato' using errcode = 'P0002';
  end if;
end;
$$;

-- Nomina o revoca un admin (deve restarne almeno uno).
create or replace function public.admin_imposta_ruolo(p_utente uuid, p_ruolo public.ruolo_utente)
returns void
language plpgsql security definer set search_path = ''
as $$
begin
  if not public.utente_admin() then
    raise exception 'Operazione riservata all''amministratore' using errcode = '42501';
  end if;
  if p_ruolo <> 'admin' and p_utente = auth.uid() then
    raise exception 'Non puoi togliere a te stesso il ruolo di admin' using errcode = '42501';
  end if;

  update public.profili set ruolo = p_ruolo where id = p_utente;
  if not found then
    raise exception 'Utente non trovato' using errcode = 'P0002';
  end if;
end;
$$;

-- Elimina definitivamente un account e i suoi dati (diritto alla cancellazione).
create or replace function public.admin_elimina_utente(p_utente uuid)
returns void
language plpgsql security definer set search_path = ''
as $$
begin
  if not public.utente_admin() then
    raise exception 'Operazione riservata all''amministratore' using errcode = '42501';
  end if;
  if p_utente = auth.uid() then
    raise exception 'Per eliminare il tuo account usa la pagina Profilo' using errcode = '42501';
  end if;

  -- Le foto nel bucket "foto" le cancella prima l'app tramite l'API Storage
  -- (Supabase non permette di cancellare i file direttamente in SQL).
  delete from auth.users where id = p_utente;   -- il profilo si cancella a cascata
end;
$$;

-- Ognuno può cancellare il proprio account (tranne l'ultimo admin).
create or replace function public.elimina_mio_account()
returns void
language plpgsql security definer set search_path = ''
as $$
declare
  v_me uuid := auth.uid();
begin
  if v_me is null then
    raise exception 'Non autenticato' using errcode = '42501';
  end if;
  if exists (select 1 from public.profili where id = v_me and ruolo = 'admin')
     and not exists (select 1 from public.profili
                     where ruolo = 'admin' and stato = 'attivo' and id <> v_me) then
    raise exception 'Sei l''unico amministratore: nomina prima un altro admin' using errcode = '42501';
  end if;

  delete from auth.users where id = v_me;   -- le foto le cancella prima l'app
end;
$$;

-- Numeri per il pannello admin.
create or replace function public.admin_riepilogo()
returns json
language plpgsql stable security definer set search_path = ''
as $$
declare
  v_attivi int;
begin
  if not public.utente_admin() then
    raise exception 'Operazione riservata all''amministratore' using errcode = '42501';
  end if;
  select count(*) into v_attivi from public.profili where stato = 'attivo';

  return json_build_object(
    'iscrizioni_in_attesa', (select count(*) from public.profili where stato = 'in_attesa'),
    'inquilini_attivi',     v_attivi,
    'segnalazioni_aperte',  (select count(*) from public.segnalazioni where stato <> 'risolta'),
    -- avvisi che almeno un inquilino attivo non ha ancora confermato
    'avvisi_non_letti',     (select count(*) from public.avvisi a
                              where (select count(*) from public.avvisi_letture l
                                       join public.profili p on p.id = l.utente_id and p.stato = 'attivo'
                                      where l.avviso_id = a.id) < v_attivi)
  );
end;
$$;

revoke execute on function
  public.admin_elenco_utenti(), public.admin_imposta_stato(uuid, public.stato_utente),
  public.admin_imposta_ruolo(uuid, public.ruolo_utente), public.admin_elimina_utente(uuid),
  public.elimina_mio_account(), public.admin_riepilogo(),
  public.utente_attivo(), public.utente_admin(),
  public.crea_profilo_nuovo_utente(), public.allinea_email_profilo(),
  public.applica_aggiornamento_segnalazione(), public.prima_riga_cronologia()
  from public, anon;

grant execute on function
  public.admin_elenco_utenti(), public.admin_imposta_stato(uuid, public.stato_utente),
  public.admin_imposta_ruolo(uuid, public.ruolo_utente), public.admin_elimina_utente(uuid),
  public.elimina_mio_account(), public.admin_riepilogo(),
  public.utente_attivo(), public.utente_admin()
  to authenticated;


-- Risultati di tutti i sondaggi (anche anonimi): solo i totali per opzione.
create or replace function public.conteggio_voti()
returns table (sondaggio_id bigint, opzione smallint, voti bigint)
language plpgsql stable security definer set search_path = ''
as $$
begin
  if not public.utente_attivo() then
    raise exception 'Non hai i permessi per questa operazione.' using errcode = '42501';
  end if;
  return query
    select v.sondaggio_id, v.opzione, count(*) from public.voti v group by v.sondaggio_id, v.opzione;
end;
$$;

revoke all on function public.conteggio_voti() from public, anon;
grant execute on function public.conteggio_voti() to authenticated;


-- =====================================================================
-- 16. STORAGE: bucket privato "foto" (segnalazioni)
--     Percorso dei file: <id utente>/<nome file>
-- =====================================================================
insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values ('foto', 'foto', false, 5242880, array['image/jpeg', 'image/png', 'image/webp'])
on conflict (id) do update
  set public = excluded.public,
      file_size_limit = excluded.file_size_limit,
      allowed_mime_types = excluded.allowed_mime_types;

drop policy if exists foto_leggi on storage.objects;
create policy foto_leggi on storage.objects for select to authenticated
  using (bucket_id = 'foto' and (select public.utente_attivo()));

drop policy if exists foto_carica on storage.objects;
create policy foto_carica on storage.objects for insert to authenticated
  with check (
    bucket_id = 'foto'
    and (storage.foldername(name))[1] = (select auth.uid())::text
    and (select public.utente_attivo())
  );

drop policy if exists foto_elimina on storage.objects;
create policy foto_elimina on storage.objects for delete to authenticated
  using (
    bucket_id = 'foto'
    and ((storage.foldername(name))[1] = (select auth.uid())::text or (select public.utente_admin()))
  );


-- =====================================================================
-- 17. REALTIME: chat, avvisi, annunci, pacchi, sondaggi, calendario e stato delle segnalazioni arrivano in diretta
--     (messaggi nuovi e pallini sempre aggiornati). Realtime rispetta le stesse regole RLS.
-- =====================================================================
do $$
declare
  t text;
begin
  if exists (select 1 from pg_publication where pubname = 'supabase_realtime') then
    foreach t in array array['messaggi', 'segnalazioni', 'avvisi', 'annunci', 'pacchi', 'sondaggi', 'eventi'] loop
      if not exists (select 1 from pg_publication_tables
                     where pubname = 'supabase_realtime' and schemaname = 'public' and tablename = t) then
        execute format('alter publication supabase_realtime add table public.%I', t);
      end if;
    end loop;
  end if;
end $$;


-- =====================================================================
-- FATTO. Prossimo passo: iscriviti dall'app, poi esegui il file
-- "supabase/primo-admin.sql" per diventare amministratore.
-- =====================================================================
