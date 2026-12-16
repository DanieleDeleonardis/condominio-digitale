// Registra il service worker e avvisa quando è pronta una nuova versione dell'app.
(function () {
    if (!('serviceWorker' in navigator)) return;

    const banner = document.getElementById('aggiornamento');
    let ricaricando = false;
    // Alla prima visita il service worker prende il controllo della pagina (clients.claim):
    // in quel caso non si ricarica, altrimenti si perderebbe quello che l'utente sta scrivendo.
    const avevaController = !!navigator.serviceWorker.controller;

    navigator.serviceWorker.addEventListener('controllerchange', function () {
        if (ricaricando || !avevaController) return;
        ricaricando = true;
        location.reload();
    });

    function mostra(worker) {
        banner.classList.add('visibile');
        document.getElementById('aggiorna-ora').onclick = function () {
            worker.postMessage({ tipo: 'ATTIVA_ORA' });
        };
    }

    navigator.serviceWorker.register('service-worker.js', { updateViaCache: 'none' }).then(function (reg) {
        if (!reg) return;
        if (reg.waiting && navigator.serviceWorker.controller) mostra(reg.waiting);

        reg.addEventListener('updatefound', function () {
            const nuovo = reg.installing;
            if (!nuovo) return;
            nuovo.addEventListener('statechange', function () {
                if (nuovo.state === 'installed' && navigator.serviceWorker.controller) mostra(nuovo);
            });
        });

        // Quando l'app torna in primo piano controlla se c'è una versione nuova.
        document.addEventListener('visibilitychange', function () {
            if (document.visibilityState === 'visible') reg.update().catch(function () { });
        });
    });
})();
