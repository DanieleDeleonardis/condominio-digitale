using Microsoft.JSInterop;

namespace CondominioDigitale.Servizi;

/// <summary>
/// Ricorda, su questo telefono, l'ultimo messaggio della chat e l'ultimo annuncio visti,
/// per mostrare i pallini "nuovi" in Home. Resta nel browser (localStorage), non nel database.
/// </summary>
public sealed class UltimiVisti(IJSRuntime js, Sessione sessione)
{
    /// <summary>Scatta quando si segna come visto qualcosa di nuovo (i pallini si aggiornano).</summary>
    public event Action? Segnato;

    private string Chiave(string sezione) => $"cd.visto.{sezione}.{sessione.Utente?.Id}";

    public async Task<long> LeggiAsync(string sezione)
    {
        try
        {
            var v = await js.InvokeAsync<string?>("localStorage.getItem", Chiave(sezione));
            return long.TryParse(v, out var n) ? n : 0;
        }
        catch (JSException) { return 0; }
    }

    public async Task SegnaAsync(string sezione, long id)
    {
        if (id <= 0 || id <= await LeggiAsync(sezione)) return;
        try { await js.InvokeVoidAsync("localStorage.setItem", Chiave(sezione), id.ToString()); }
        catch (JSException) { return; }
        Segnato?.Invoke();
    }
}
