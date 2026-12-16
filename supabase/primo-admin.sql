-- =====================================================================
--  Rende amministratore il primo utente (tu).
--  1. Iscriviti dall'app e conferma l'email.
--  2. Qui sotto sostituisci l'email con la tua.
--  3. Supabase → SQL Editor → incolla → Run.
--  Da quel momento gli altri admin si nominano dall'app (Admin → Inquilini).
-- =====================================================================
update public.profili
   set ruolo = 'admin',
       stato = 'attivo',
       approvato_il = coalesce(approvato_il, now())
 where email = lower(trim('LA-TUA-EMAIL@esempio.it'));

-- Controllo: deve comparire una riga con il tuo nome.
select nome, email, ruolo, stato from public.profili where ruolo = 'admin';
