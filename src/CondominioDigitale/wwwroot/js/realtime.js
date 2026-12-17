// Client minimo per Supabase Realtime (protocollo Phoenix su WebSocket), senza librerie.
// Ascolta le modifiche di una o più tabelle (postgres_changes): il server applica le stesse regole RLS,
// quindi serve il token dell'utente collegato. Se la connessione cade si riconnette da solo;
// lo stato (in diretta / no) viene comunicato a Blazor, che nel frattempo aggiorna ogni 20 secondi.
(function () {
    class Canale {
        constructor(url, chiave, token, tabelle, dotnet) {
            this.url = url.replace(/^http/, 'ws') + '/realtime/v1/websocket?apikey=' + encodeURIComponent(chiave) + '&vsn=1.0.0';
            this.token = token;
            this.tabelle = Array.isArray(tabelle) ? tabelle : [tabelle];
            this.dotnet = dotnet;
            this.argomento = 'realtime:' + this.tabelle.join('-');
            this.contatore = 0;
            this.tentativi = 0;
            this.connesso = false;
            this.chiuso = false;
            this.quandoVisibile = () => {
                if (document.visibilityState === 'visible' && !this.connesso) this.apri();
            };
            document.addEventListener('visibilitychange', this.quandoVisibile);
            this.apri();
        }

        invia(argomento, evento, dati, rif) {
            if (!this.ws || this.ws.readyState !== WebSocket.OPEN) return;
            const ref = rif || String(++this.contatore);
            this.ws.send(JSON.stringify({ topic: argomento, event: evento, payload: dati, ref: ref, join_ref: this.rifIngresso }));
            return ref;
        }

        stato(connesso) {
            if (this.connesso === connesso) return;
            this.connesso = connesso;
            this.dotnet.invokeMethodAsync('StatoRealtime', connesso).catch(function () { });
        }

        apri() {
            if (this.chiuso) return;
            clearTimeout(this.timerRiprova);
            if (this.ws && this.ws.readyState <= WebSocket.OPEN) return;

            const ws = new WebSocket(this.url);
            this.ws = ws;
            ws.onopen = () => {
                this.rifIngresso = String(++this.contatore);
                this.invia(this.argomento, 'phx_join', {
                    config: {
                        broadcast: { self: false },
                        presence: { key: '' },
                        postgres_changes: this.tabelle.map(t => ({ event: '*', schema: 'public', table: t })),
                        private: false
                    },
                    access_token: this.token
                }, this.rifIngresso);
                clearInterval(this.battito);
                this.battito = setInterval(() => this.invia('phoenix', 'heartbeat', {}), 25000);
            };
            ws.onmessage = (e) => {
                let m;
                try { m = JSON.parse(e.data); } catch { return; }
                if (m.topic !== this.argomento) return;
                if (m.event === 'phx_reply' && m.ref === this.rifIngresso) {
                    const ok = m.payload && m.payload.status === 'ok';
                    if (ok) this.tentativi = 0;
                    this.stato(ok);
                } else if (m.event === 'system' && m.payload && m.payload.status === 'error') {
                    this.stato(false);
                } else if (m.event === 'postgres_changes' && m.payload && m.payload.data) {
                    const d = m.payload.data;
                    const riga = d.type === 'DELETE' ? d.old_record : d.record;
                    this.dotnet.invokeMethodAsync('ModificaRealtime', d.type, JSON.stringify(riga || {}), d.table || '').catch(function () { });
                } else if (m.event === 'phx_error' || m.event === 'phx_close') {
                    ws.close();
                }
            };
            ws.onclose = () => {
                clearInterval(this.battito);
                this.stato(false);
                if (this.ws === ws) this.ws = null;
                if (this.chiuso) return;
                const attesa = Math.min(30000, 1000 * Math.pow(2, this.tentativi++));
                this.timerRiprova = setTimeout(() => this.apri(), attesa);
            };
        }

        // Il token dell'utente scade dopo un'ora: Blazor lo rinnova e lo passa qui.
        aggiornaToken(token) {
            if (!token || token === this.token) return;
            this.token = token;
            if (this.connesso) this.invia(this.argomento, 'access_token', { access_token: token });
        }

        chiudi() {
            this.chiuso = true;
            clearTimeout(this.timerRiprova);
            clearInterval(this.battito);
            document.removeEventListener('visibilitychange', this.quandoVisibile);
            if (this.ws) this.ws.close();
        }
    }

    window.cdRealtime = {
        // tabelle: il nome di una tabella o un elenco (un solo canale per più tabelle).
        crea: function (url, chiave, token, tabelle, dotnet) {
            return new Canale(url, chiave, token, tabelle, dotnet);
        }
    };

    // Piccoli aiuti per lo scorrimento della pagina (chat).
    window.cdPagina = {
        inFondo: function () {
            return window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 120;
        },
        vaiInFondo: function () {
            window.scrollTo(0, document.documentElement.scrollHeight);
        },
        altezza: function () {
            return document.documentElement.scrollHeight;
        },
        mantieni: function (altezzaPrima) {
            // Dopo aver caricato messaggi più vecchi in cima, resta dove eri.
            window.scrollBy(0, document.documentElement.scrollHeight - altezzaPrima);
        }
    };
})();
