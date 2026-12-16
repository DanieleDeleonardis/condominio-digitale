using System.Text.Json.Serialization;

namespace CondominioDigitale.Modelli;

// I nomi delle proprietà diventano snake_case (CreatoIl → creato_il) e
// gli enum diventano testo (InAttesa → in_attesa): vedi Json.Opzioni.

public enum StatoUtente { InAttesa, Attivo, Disattivato }

public enum RuoloUtente { Inquilino, Admin }

/// <summary>Profilo visibile all'interno dell'app (senza email: i vicini non la vedono).</summary>
public sealed class Profilo
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public short Piano { get; set; }
    public string Interno { get; set; } = "";
    public RuoloUtente Ruolo { get; set; }
    public StatoUtente Stato { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public DateTimeOffset? ApprovatoIl { get; set; }

    public bool IsAdmin => Ruolo == RuoloUtente.Admin;

    /// <summary>Colonne da chiedere a PostgREST (l'email non è leggibile, quindi niente "*").</summary>
    public const string Colonne = "id,nome,piano,interno,ruolo,stato,creato_il,approvato_il";
}

/// <summary>Riga restituita da admin_elenco_utenti(): include l'email.</summary>
public sealed class UtenteAdmin
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public string Email { get; set; } = "";
    public short Piano { get; set; }
    public string Interno { get; set; } = "";
    public RuoloUtente Ruolo { get; set; }
    public StatoUtente Stato { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public DateTimeOffset? ApprovatoIl { get; set; }
}

public sealed class Riepilogo
{
    public int IscrizioniInAttesa { get; set; }
    public int InquiliniAttivi { get; set; }
    public int SegnalazioniAperte { get; set; }
    public int AvvisiNonLetti { get; set; }
}

// ---- Auth ----

public sealed class UtenteAuth
{
    public Guid Id { get; set; }
    public string? Email { get; set; }
}

public sealed class SessioneAuth
{
    public string AccessToken { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    /// <summary>Scadenza dell'access token, in secondi Unix.</summary>
    public long ExpiresAt { get; set; }
    public int ExpiresIn { get; set; }
    public UtenteAuth? User { get; set; }

    [JsonIgnore]
    public bool InScadenza => DateTimeOffset.UtcNow.ToUnixTimeSeconds() > ExpiresAt - 60;
}
