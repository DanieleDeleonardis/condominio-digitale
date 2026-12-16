namespace CondominioDigitale.Servizi;

/// <summary>
/// Configurazione letta da wwwroot/appsettings.json, sezione "Supabase".
/// Contiene SOLO dati pubblici: l'URL del progetto e la chiave pubblica
/// (anon / publishable). La chiave service_role non va mai nel codice.
/// </summary>
public sealed class SupabaseOpzioni
{
    public string Url { get; set; } = "";
    public string ChiavePubblica { get; set; } = "";

    public bool Configurato =>
        Uri.TryCreate(Url, UriKind.Absolute, out _)
        && !string.IsNullOrWhiteSpace(ChiavePubblica)
        && !ChiavePubblica.Contains("INCOLLA", StringComparison.OrdinalIgnoreCase);
}
