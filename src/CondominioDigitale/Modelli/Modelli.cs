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

// ---- Fase 2: avvisi e segnalazioni ----

public enum StatoSegnalazione { Ricevuta, PresaInCarico, TecnicoChiamato, Risolta }

/// <summary>Nome e interno di chi ha scritto (risorsa incorporata da PostgREST: autore:profili(...)).</summary>
public sealed class Autore
{
    public string Nome { get; set; } = "";
    public short Piano { get; set; }
    public string Interno { get; set; } = "";
}

/// <summary>Risultato di un conteggio incorporato, es. conferme:segnalazioni_conferme(count).</summary>
public sealed class Conteggio
{
    public int Count { get; set; }
}

public sealed class Avviso
{
    public long Id { get; set; }
    public string Titolo { get; set; } = "";
    public string Testo { get; set; } = "";
    public bool InEvidenza { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public DateTimeOffset AggiornatoIl { get; set; }
    public Autore? Autore { get; set; }
    public List<Conteggio>? Letture { get; set; }

    public int NumeroLetture => Letture?.FirstOrDefault()?.Count ?? 0;

    public const string Colonne = "id,titolo,testo,in_evidenza,creato_il,aggiornato_il,autore:profili!avvisi_autore_id_fkey(nome,piano,interno)";
}

public sealed class Lettura
{
    public long AvvisoId { get; set; }
    public Guid UtenteId { get; set; }
    public DateTimeOffset LettoIl { get; set; }
}

public sealed class Impianto
{
    public long Id { get; set; }
    public string Nome { get; set; } = "";
    public string? Descrizione { get; set; }
    public string Codice { get; set; } = "";
    public bool Attivo { get; set; }
}

public sealed class Segnalazione
{
    public long Id { get; set; }
    public string Titolo { get; set; } = "";
    public string? Descrizione { get; set; }
    public long? ImpiantoId { get; set; }
    public string? Luogo { get; set; }
    public StatoSegnalazione Stato { get; set; }
    public Guid? AutoreId { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public DateTimeOffset AggiornatoIl { get; set; }
    public DateTimeOffset? RisoltaIl { get; set; }
    public Autore? Autore { get; set; }
    public Impianto? Impianto { get; set; }
    public List<Conteggio>? Conferme { get; set; }
    public List<Conteggio>? Foto { get; set; }

    public int NumeroConferme => Conferme?.FirstOrDefault()?.Count ?? 0;
    public int NumeroFoto => Foto?.FirstOrDefault()?.Count ?? 0;
    public string DoveSi => Impianto?.Nome ?? (string.IsNullOrWhiteSpace(Luogo) ? "Luogo non indicato" : Luogo!);

    public const string Colonne =
        "id,titolo,descrizione,impianto_id,luogo,stato,autore_id,creato_il,aggiornato_il,risolta_il," +
        "autore:profili!segnalazioni_autore_id_fkey(nome,piano,interno),impianto:impianti(id,nome,descrizione,codice,attivo)," +
        "conferme:segnalazioni_conferme(count),foto:segnalazioni_foto(count)";
}

public sealed class FotoSegnalazione
{
    public long Id { get; set; }
    public long SegnalazioneId { get; set; }
    public string Percorso { get; set; } = "";
    public Guid? CaricataDa { get; set; }
}

public sealed class AggiornamentoSegnalazione
{
    public long Id { get; set; }
    public StatoSegnalazione Stato { get; set; }
    public string? Nota { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public Autore? Autore { get; set; }

    public const string Colonne = "id,stato,nota,creato_il,autore:profili(nome,piano,interno)";
}

// ---------------------------------------------------------------------
// Fase 3: chat comune e bacheca
// ---------------------------------------------------------------------

public sealed class Messaggio
{
    // messaggi ha una sola relazione con profili: l'autore si incorpora senza indicare la chiave.
    public const string Colonne = "id,autore_id,testo,creato_il,autore:profili(nome,piano,interno)";

    public long Id { get; set; }
    public Guid? AutoreId { get; set; }
    public string Testo { get; set; } = "";
    public DateTimeOffset CreatoIl { get; set; }
    public Autore? Autore { get; set; }
}

/// <summary>Riga minima ricevuta dal realtime (serve solo l'id).</summary>
public sealed class RigaRealtime
{
    public long Id { get; set; }
}

public sealed class Annuncio
{
    // Tra annunci e profili ci sono due relazioni (autore e "mi piace"): l'autore va indicato con la chiave.
    public const string Colonne = "id,autore_id,categoria,titolo,testo,creato_il,aggiornato_il," +
        "autore:profili!annunci_autore_id_fkey(nome,piano,interno),mi_piace:annunci_mi_piace(count)";

    public long Id { get; set; }
    public Guid? AutoreId { get; set; }
    public string Categoria { get; set; } = "altro";
    public string Titolo { get; set; } = "";
    public string? Testo { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public DateTimeOffset AggiornatoIl { get; set; }
    public Autore? Autore { get; set; }
    public List<Conteggio>? MiPiace { get; set; }

    public int NumeroMiPiace => MiPiace?.FirstOrDefault()?.Count ?? 0;
}

/// <summary>Un "mi piace" a un annuncio, con il nome del vicino.</summary>
public sealed class MiPiace
{
    public const string Colonne = "utente_id,creato_il,utente:profili(nome,piano,interno)";

    public Guid UtenteId { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public Autore? Utente { get; set; }
}

/// <summary>Le categorie della bacheca (devono coincidere con il check in schema.sql).</summary>
public static class CategorieAnnuncio
{
    public sealed record Categoria(string Valore, string Etichetta, string Icona, string Suggerimento);

    public static readonly Categoria[] Tutte =
    [
        new("regalo", "Regalo", "regalo", "es. Regalo seggiolino auto per bambini"),
        new("cerco", "Cerco", "lente", "es. Cerco qualcuno che annaffi le piante ad agosto"),
        new("offro", "Offro", "etichetta", "es. Offro ripetizioni di matematica"),
        new("prestito", "Presto", "scambio", "es. Presto trapano e scala"),
        new("altro", "Altro", "bacheca", "es. Ho trovato un mazzo di chiavi in cortile"),
    ];

    public static Categoria Di(string valore) => Tutte.FirstOrDefault(c => c.Valore == valore) ?? Tutte[^1];
}

// ---------------------------------------------------------------------
// Fase 4: vita di palazzo (pacchi, calendario e turni, decisioni)
// ---------------------------------------------------------------------

/// <summary>"Oggi sono a casa".</summary>
public sealed class Presenza
{
    public const string Colonne = "utente_id,giorno,utente:profili(nome,piano,interno)";

    public Guid UtenteId { get; set; }
    public DateOnly Giorno { get; set; }
    public Autore? Utente { get; set; }
}

/// <summary>Un pacco ritirato da un vicino per un altro.</summary>
public sealed class Pacco
{
    // Due relazioni con profili (destinatario e custode): vanno indicate con la chiave.
    public const string Colonne = "id,destinatario_id,custode_id,nota,creato_il,consegnato_il," +
        "destinatario:profili!pacchi_destinatario_id_fkey(nome,piano,interno)," +
        "custode:profili!pacchi_custode_id_fkey(nome,piano,interno)";

    public long Id { get; set; }
    public Guid DestinatarioId { get; set; }
    public Guid CustodeId { get; set; }
    public string? Nota { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public DateTimeOffset? ConsegnatoIl { get; set; }
    public Autore? Destinatario { get; set; }
    public Autore? Custode { get; set; }
}

/// <summary>Un appuntamento del palazzo, eventualmente ripetuto e con turni a rotazione tra interni.</summary>
public sealed class Evento
{
    public const string Colonne = "id,titolo,categoria,giorno,ora,ripeti,fino_al,nota,turno";

    public long Id { get; set; }
    public string Titolo { get; set; } = "";
    public string Categoria { get; set; } = "altro";
    public DateOnly Giorno { get; set; }
    public string? Ora { get; set; }
    public string Ripeti { get; set; } = "mai";
    public DateOnly? FinoAl { get; set; }
    public string? Nota { get; set; }
    public string[]? Turno { get; set; }
}

public static class CategorieEvento
{
    public sealed record Categoria(string Valore, string Etichetta, string Icona);

    public static readonly Categoria[] Tutte =
    [
        new("rifiuti", "Rifiuti", "cestino"),
        new("pulizie", "Pulizie", "scopa"),
        new("scadenza", "Scadenza", "clessidra"),
        new("incontro", "Incontro", "persone"),
        new("altro", "Altro", "calendario"),
    ];

    public static Categoria Di(string valore) => Tutte.FirstOrDefault(c => c.Valore == valore) ?? Tutte[^1];

    public static readonly (string Valore, string Etichetta)[] Ripetizioni =
    [
        ("mai", "Una volta"), ("settimana", "Ogni settimana"), ("due_settimane", "Ogni 2 settimane"), ("mese", "Ogni mese"),
    ];
}

/// <summary>Un sondaggio consultivo tra vicini.</summary>
public sealed class Sondaggio
{
    public const string Colonne = "id,autore_id,domanda,dettagli,opzioni,anonimo,chiude_il,chiuso,creato_il,autore:profili!sondaggi_autore_id_fkey(nome,piano,interno)";

    public long Id { get; set; }
    public Guid? AutoreId { get; set; }
    public string Domanda { get; set; } = "";
    public string? Dettagli { get; set; }
    public string[] Opzioni { get; set; } = [];
    public bool Anonimo { get; set; }
    public DateTimeOffset? ChiudeIl { get; set; }
    public bool Chiuso { get; set; }
    public DateTimeOffset CreatoIl { get; set; }
    public Autore? Autore { get; set; }

    public bool Aperto => !Chiuso && (ChiudeIl is null || ChiudeIl > DateTimeOffset.Now);
}

public sealed class Voto
{
    public const string Colonne = "sondaggio_id,utente_id,opzione,utente:profili(nome,piano,interno)";

    public long SondaggioId { get; set; }
    public Guid UtenteId { get; set; }
    public short Opzione { get; set; }
    public Autore? Utente { get; set; }
}

/// <summary>Riga di conteggio_voti(): totale dei voti per opzione (anche nei sondaggi anonimi).</summary>
public sealed class ConteggioVoti
{
    public long SondaggioId { get; set; }
    public short Opzione { get; set; }
    public int Voti { get; set; }
}
