using CondominioDigitale.Modelli;
using Microsoft.AspNetCore.Components;

namespace CondominioDigitale.Servizi;

/// <summary>
/// Stato dell'utente nell'app: chi è collegato e qual è il suo profilo.
/// I componenti si iscrivono all'evento <see cref="Cambiata"/>.
/// Ricorda: i controlli qui servono solo all'interfaccia; i permessi veri
/// sono le regole RLS nel database.
/// </summary>
public sealed class Sessione(SupabaseClient supabase, NavigationManager nav)
{
    private Task? _inizializzazione;

    public bool Pronta { get; private set; }
    public UtenteAuth? Utente => supabase.Sessione?.User;
    public Profilo? Profilo { get; private set; }

    public bool Collegato => Utente is not null;
    public bool Attivo => Profilo?.Stato == StatoUtente.Attivo;
    public bool Admin => Attivo && Profilo!.IsAdmin;

    /// <summary>Messaggio da mostrare una volta (es. "email confermata", "link scaduto").</summary>
    public string? Avviso { get; set; }
    /// <summary>True se si è arrivati da un link "reimposta password".</summary>
    public bool RecuperoPassword { get; set; }

    public event Action? Cambiata;

    public Task AssicuraInizializzataAsync() => _inizializzazione ??= InizializzaAsync();

    private async Task InizializzaAsync()
    {
        try
        {
            if (supabase.Configurato)
            {
                if (!await GestisciLinkEmailAsync())
                    await supabase.CaricaSessioneSalvataAsync();
                if (Collegato) await CaricaProfiloAsync();
            }
        }
        catch (ErroreSupabase e)
        {
            Avviso = e.Message;
        }
        finally
        {
            Pronta = true;
            Notifica();
        }
    }

    /// <summary>
    /// I link nelle email di Supabase riportano all'app con i token nel frammento:
    /// #access_token=…&amp;refresh_token=…&amp;type=signup|recovery  oppure  #error=…
    /// </summary>
    private async Task<bool> GestisciLinkEmailAsync()
    {
        var uri = new Uri(nav.Uri);
        if (string.IsNullOrEmpty(uri.Fragment) || uri.Fragment.Length < 2) return false;

        var parametri = uri.Fragment[1..]
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]),
                          p => p.Length > 1 ? Uri.UnescapeDataString(p[1].Replace('+', ' ')) : "");

        if (!parametri.ContainsKey("access_token") && !parametri.ContainsKey("error")) return false;

        // Toglie i token dalla barra degli indirizzi.
        var senzaFrammento = uri.GetLeftPart(UriPartial.Path) + uri.Query;

        if (parametri.TryGetValue("error_code", out var codiceErrore) || parametri.ContainsKey("error"))
        {
            Avviso = ErroreSupabase.Traduci(codiceErrore, null);
            nav.NavigateTo(senzaFrammento, replace: true);
            return false;
        }

        _ = int.TryParse(parametri.GetValueOrDefault("expires_in"), out var scadenza);
        await supabase.ImpostaSessioneDaLinkAsync(
            parametri["access_token"], parametri.GetValueOrDefault("refresh_token") ?? "", scadenza > 0 ? scadenza : 3600);

        var tipo = parametri.GetValueOrDefault("type");
        if (tipo == "recovery")
        {
            RecuperoPassword = true;
            nav.NavigateTo("nuova-password", replace: true);
        }
        else
        {
            if (tipo is "signup" or "email_change") Avviso = "Email confermata. Grazie!";
            nav.NavigateTo(senzaFrammento, replace: true);
        }
        return true;
    }

    public async Task CaricaProfiloAsync()
    {
        if (Utente is null) { Profilo = null; return; }
        Profilo = await supabase.SelezionaUnoAsync<Profilo>(
            $"profili?select={Modelli.Profilo.Colonne}&id=eq.{Utente.Id}");
        Notifica();
    }

    public async Task AccediAsync(string email, string password)
    {
        await supabase.AccediAsync(email.Trim(), password);
        await CaricaProfiloAsync();
    }

    public async Task EsciAsync()
    {
        await supabase.EsciAsync();
        Profilo = null;
        RecuperoPassword = false;
        Notifica();
        nav.NavigateTo("accedi");
    }

    /// <summary>Dopo la cancellazione dell'account: pulisce tutto senza chiamare il server.</summary>
    public async Task DimenticaAsync()
    {
        await supabase.EsciAsync();
        Profilo = null;
        Notifica();
    }

    public void Notifica() => Cambiata?.Invoke();
}
