using CondominioDigitale.Modelli;
using Microsoft.JSInterop;

namespace CondominioDigitale.Servizi;

/// <summary>
/// I numeri dei pallini (Home e barra in basso), sempre aggiornati mentre l'app è aperta:
/// ascolta in tempo reale avvisi, messaggi, annunci, segnalazioni, pacchi, decisioni e calendario e ricalcola i conteggi.
/// Se il realtime non è collegato ricalcola ogni 20 secondi; le iscrizioni in attesa
/// (solo admin) si ricontrollano ogni minuto. Lo avvia e lo ferma MainLayout.
/// </summary>
public sealed class Contatori : IAsyncDisposable
{
    private static readonly string[] Tabelle = ["avvisi", "messaggi", "annunci", "segnalazioni", "pacchi", "sondaggi", "eventi"];

    private readonly SupabaseClient supabase;
    private readonly Sessione sessione;
    private readonly UltimiVisti visti;
    private readonly IJSRuntime js;

    private IJSObjectReference? canale;
    private DotNetObjectReference<Contatori>? rif;
    private CancellationTokenSource? fine;
    private readonly SemaphoreSlim inCorso = new(1, 1);
    private bool connesso, daAvvisare;
    private int versione;

    public Contatori(SupabaseClient supabase, Sessione sessione, UltimiVisti visti, IJSRuntime js)
    {
        this.supabase = supabase;
        this.sessione = sessione;
        this.visti = visti;
        this.js = js;
        // Quando si apre la chat o la bacheca il pallino si azzera.
        visti.Segnato += Pianifica;
    }

    public int AvvisiNonLetti { get; private set; }
    public int ChatNuovi { get; private set; }
    public int BachecaNuovi { get; private set; }
    public int SegnalazioniAperte { get; private set; }
    public int IscrizioniInAttesa { get; private set; }
    /// <summary>Pacchi che un vicino ha ritirato per me e che non ho ancora preso.</summary>
    public int PacchiPerMe { get; private set; }
    /// <summary>Decisioni aperte in cui non ho ancora votato.</summary>
    public int DecisioniDaVotare { get; private set; }

    /// <summary>Qualcosa è cambiato: la Home ricarica i suoi elenchi, la barra i pallini.</summary>
    public event Action? Cambiati;

    public bool Avviato => fine is not null;

    public async Task AvviaAsync()
    {
        if (Avviato) return;
        fine = new CancellationTokenSource();
        await AggiornaAsync();

        rif = DotNetObjectReference.Create(this);
        try
        {
            canale = await js.InvokeAsync<IJSObjectReference>("cdRealtime.crea",
                supabase.UrlProgetto, supabase.ChiavePubblica, await supabase.TokenAsync(), Tabelle, rif);
        }
        catch (Exception e) when (e is JSException or ErroreSupabase) { }

        _ = CicloAsync(fine.Token);
    }

    public async Task FermaAsync()
    {
        if (fine is null) return;
        fine.Cancel();
        fine = null;
        if (canale is not null)
        {
            try
            {
                await canale.InvokeVoidAsync("chiudi");
                await canale.DisposeAsync();
            }
            catch (JSDisconnectedException) { }
            canale = null;
        }
        rif?.Dispose();
        rif = null;
        connesso = false;
        AvvisiNonLetti = ChatNuovi = BachecaNuovi = SegnalazioniAperte = IscrizioniInAttesa = PacchiPerMe = DecisioniDaVotare = 0;
    }

    [JSInvokable]
    public Task ModificaRealtime(string tipo, string riga, string tabella)
    {
        // Anche se i numeri restano uguali (es. cambia lo stato di una segnalazione) la Home va ricaricata.
        daAvvisare = true;
        Pianifica();
        return Task.CompletedTask;
    }

    [JSInvokable]
    public Task StatoRealtime(bool collegato)
    {
        connesso = collegato;
        // Al ricollegamento (es. telefono riacceso) recupera ciò che è successo nel frattempo.
        if (collegato) { daAvvisare = true; Pianifica(); }
        return Task.CompletedTask;
    }

    /// <summary>Ricalcola tra poco: più eventi ravvicinati diventano un solo aggiornamento.</summary>
    public async void Pianifica()
    {
        var mia = ++versione;
        try
        {
            await Task.Delay(600);
            if (mia == versione && Avviato) await AggiornaAsync();
        }
        catch (Exception) { /* un aggiornamento perso si recupera al giro successivo */ }
    }

    private async Task CicloAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        var giro = 0;
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                giro++;
                try
                {
                    // Il token dura un'ora: lo rinnova e lo ripassa al canale realtime.
                    var token = await supabase.TokenAsync();
                    if (canale is not null && token is not null) await canale.InvokeVoidAsync("aggiornaToken", token);
                    // In diretta basta un controllo al minuto (per le iscrizioni, che non passano dal realtime).
                    if (!connesso || giro % 3 == 0) await AggiornaAsync();
                }
                catch (Exception e) when (e is JSException or ErroreSupabase or JSDisconnectedException) { }
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task AggiornaAsync()
    {
        if (!sessione.Attivo || sessione.Utente is not { } utente) return;
        if (!await inCorso.WaitAsync(0)) { Pianifica(); return; }
        try
        {
            var io = utente.Id;
            var chatVisto = await visti.LeggiAsync("chat");
            var bachecaVisto = await visti.LeggiAsync("bacheca");

            var avvisi = supabase.SelezionaAsync<RigaRealtime>("avvisi?select=id&order=id.desc&limit=100");
            var letture = supabase.SelezionaAsync<Lettura>($"avvisi_letture?select=avviso_id&utente_id=eq.{io}");
            var chat = supabase.SelezionaAsync<RigaRealtime>($"messaggi?select=id&id=gt.{chatVisto}&autore_id=neq.{io}&limit=10");
            var bacheca = supabase.SelezionaAsync<RigaRealtime>($"annunci?select=id&id=gt.{bachecaVisto}&autore_id=neq.{io}&limit=10");
            var aperte = supabase.SelezionaAsync<RigaRealtime>("segnalazioni?select=id&stato=neq.risolta");
            var pacchi = supabase.SelezionaAsync<RigaRealtime>($"pacchi?select=id&destinatario_id=eq.{io}&consegnato_il=is.null");
            var adesso = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            var sondaggi = supabase.SelezionaAsync<RigaRealtime>($"sondaggi?select=id&chiuso=is.false&or=(chiude_il.is.null,chiude_il.gt.{adesso})");
            var votati = supabase.SelezionaAsync<Voto>($"voti?select=sondaggio_id,utente_id,opzione&utente_id=eq.{io}");
            var riepilogo = sessione.Admin ? supabase.RpcAsync<Riepilogo>("admin_riepilogo") : Task.FromResult<Riepilogo?>(null);

            var mieiVoti = (await votati).Select(v => v.SondaggioId).ToHashSet();
            var letti = (await letture).Select(l => l.AvvisoId).ToHashSet();
            var nuovi = (
                Avvisi: (await avvisi).Count(a => !letti.Contains(a.Id)),
                Chat: (await chat).Count,
                Bacheca: (await bacheca).Count,
                Aperte: (await aperte).Count,
                Iscrizioni: (await riepilogo)?.IscrizioniInAttesa ?? 0,
                Pacchi: (await pacchi).Count,
                Decisioni: (await sondaggi).Count(s => !mieiVoti.Contains(s.Id)));

            var cambiato = nuovi != (AvvisiNonLetti, ChatNuovi, BachecaNuovi, SegnalazioniAperte, IscrizioniInAttesa, PacchiPerMe, DecisioniDaVotare);
            (AvvisiNonLetti, ChatNuovi, BachecaNuovi, SegnalazioniAperte, IscrizioniInAttesa, PacchiPerMe, DecisioniDaVotare) = nuovi;
            if (cambiato || daAvvisare) Cambiati?.Invoke();
            daAvvisare = false;
        }
        catch (ErroreSupabase) { }
        finally { inCorso.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        visti.Segnato -= Pianifica;
        await FermaAsync();
    }
}
