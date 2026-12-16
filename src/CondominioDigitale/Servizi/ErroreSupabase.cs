namespace CondominioDigitale.Servizi;

/// <summary>Errore già tradotto in un messaggio italiano da mostrare all'utente.</summary>
public sealed class ErroreSupabase(string messaggio, string? codice = null, int stato = 0) : Exception(messaggio)
{
    public string? Codice { get; } = codice;
    public int StatoHttp { get; } = stato;

    public static string Traduci(string? codice, string? messaggio) => codice switch
    {
        // Auth (GoTrue)
        "invalid_credentials" or "invalid_grant" => "Email o password non corretti.",
        "email_not_confirmed" => "Devi prima confermare l'email: apri il link che ti abbiamo inviato.",
        "user_already_exists" or "email_exists" => "Esiste già un account con questa email.",
        "weak_password" => "Password troppo debole: usa almeno 8 caratteri, con lettere e numeri.",
        "over_email_send_rate_limit" or "over_request_rate_limit" =>
            "Troppi tentativi in poco tempo. Riprova tra qualche minuto.",
        "signup_disabled" => "Le iscrizioni sono chiuse in questo momento.",
        "email_address_invalid" or "validation_failed" => "Indirizzo email non valido.",
        "same_password" => "La nuova password deve essere diversa da quella attuale.",
        "otp_expired" => "Il link è scaduto o è già stato usato. Richiedine uno nuovo.",
        "session_not_found" or "refresh_token_not_found" or "bad_jwt" =>
            "La sessione è scaduta. Accedi di nuovo.",
        // PostgREST / Postgres
        "42501" when messaggio is not null && !messaggio.StartsWith("permission denied", StringComparison.OrdinalIgnoreCase)
            => messaggio,
        "42501" => "Non hai i permessi per questa operazione.",
        "P0001" or "P0002" when !string.IsNullOrWhiteSpace(messaggio) => messaggio!,
        "23514" => "Alcuni dati non sono validi. Controlla i campi e riprova.",
        "23505" => "Questo elemento esiste già.",
        "PGRST301" or "PGRST303" => "La sessione è scaduta. Accedi di nuovo.",
        _ when messaggio?.StartsWith("new row violates row-level security", StringComparison.OrdinalIgnoreCase) == true
            => "Non hai i permessi per questa operazione.",
        _ => "Qualcosa è andato storto. Riprova tra poco.",
    };
}
