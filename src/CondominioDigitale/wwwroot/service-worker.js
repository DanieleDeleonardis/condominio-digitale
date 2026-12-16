// In sviluppo non si usa la cache offline: ogni richiesta va in rete.
// La versione pubblicata è service-worker.published.js.
self.addEventListener('fetch', () => { });
self.addEventListener('message', event => {
    if (event.data && event.data.tipo === 'ATTIVA_ORA') self.skipWaiting();
});
