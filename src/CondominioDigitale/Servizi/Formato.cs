using CondominioDigitale.Modelli;

namespace CondominioDigitale.Servizi;

/// <summary>Testi e date in italiano, senza dipendere dai dati di cultura del browser.</summary>
public static class Formato
{
    private static readonly string[] Mesi =
        ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno",
         "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"];

    public static string Piano(int piano) => piano == 0 ? "Piano terra" : $"{piano}° piano";
    public static string PianoBreve(int piano) => piano == 0 ? "PT" : $"{piano}°";

    public static string Data(DateTimeOffset d)
    {
        var l = d.ToLocalTime();
        return $"{l.Day} {Mesi[l.Month - 1]} {l.Year}";
    }

    public static string Quando(DateTimeOffset d)
    {
        var l = d.ToLocalTime();
        var oggi = DateTimeOffset.Now.Date;
        var ora = $"{l.Hour:00}:{l.Minute:00}";
        if (l.Date == oggi) return $"oggi alle {ora}";
        if (l.Date == oggi.AddDays(-1)) return $"ieri alle {ora}";
        return l.Year == oggi.Year ? $"{l.Day} {Mesi[l.Month - 1]}" : Data(d);
    }

    public static string Stato(StatoUtente s) => s switch
    {
        StatoUtente.InAttesa => "In attesa",
        StatoUtente.Attivo => "Attivo",
        _ => "Disattivato",
    };

    public static string Iniziali(string nome)
    {
        var parti = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parti.Length switch
        {
            0 => "?",
            1 => parti[0][..1].ToUpperInvariant(),
            _ => (parti[0][..1] + parti[^1][..1]).ToUpperInvariant(),
        };
    }

    public static string Saluto()
    {
        var h = DateTime.Now.Hour;
        return h < 13 ? "Buongiorno" : h < 18 ? "Buon pomeriggio" : "Buonasera";
    }

    public static string Stato(StatoSegnalazione s) => s switch
    {
        StatoSegnalazione.Ricevuta => "Ricevuta",
        StatoSegnalazione.PresaInCarico => "Presa in carico",
        StatoSegnalazione.TecnicoChiamato => "Tecnico chiamato",
        _ => "Risolta",
    };

    /// <summary>Classe della pillola per lo stato di una segnalazione.</summary>
    public static string ClasseStato(StatoSegnalazione s) => s switch
    {
        StatoSegnalazione.Ricevuta => "pillola-spenta",
        StatoSegnalazione.PresaInCarico => "pillola-attesa",
        StatoSegnalazione.TecnicoChiamato => "pillola-tecnico",
        _ => "",
    };

    public static string QuandoCompleto(DateTimeOffset d)
    {
        var l = d.ToLocalTime();
        return $"{Data(d)} · {l.Hour:00}:{l.Minute:00}";
    }

    /// <summary>"oggi", "ieri", "3 giorni fa"… per raggruppare gli elenchi.</summary>
    public static string Gruppo(DateTimeOffset d)
    {
        var giorni = (DateTimeOffset.Now.Date - d.ToLocalTime().Date).Days;
        return giorni switch
        {
            <= 0 => "Oggi",
            1 => "Ieri",
            < 7 => $"{giorni} giorni fa",
            _ => $"{Mesi[d.ToLocalTime().Month - 1][..1].ToUpperInvariant()}{Mesi[d.ToLocalTime().Month - 1][1..]} {d.ToLocalTime().Year}",
        };
    }

    /// <summary>"Oggi", "Ieri", "3 dicembre" (con l'anno se non è quello corrente): separatori della chat.</summary>
    public static string Giorno(DateTimeOffset d)
    {
        var l = d.ToLocalTime();
        var oggi = DateTimeOffset.Now.Date;
        if (l.Date == oggi) return "Oggi";
        if (l.Date == oggi.AddDays(-1)) return "Ieri";
        return l.Year == oggi.Year ? $"{l.Day} {Mesi[l.Month - 1]}" : Data(d);
    }

    public static string Ora(DateTimeOffset d)
    {
        var l = d.ToLocalTime();
        return $"{l.Hour:00}:{l.Minute:00}";
    }

    /// <summary>Numero per i pallini: oltre 9 diventa "9+".</summary>
    public static string Pallino(int n) => n > 9 ? "9+" : n.ToString();

    private static readonly string[] GiorniSettimana = ["domenica", "lunedì", "martedì", "mercoledì", "giovedì", "venerdì", "sabato"];

    /// <summary>"Oggi", "Domani", "lunedì 22 dicembre" (con l'anno se diverso): intestazioni del calendario.</summary>
    public static string GiornoCalendario(DateOnly d)
    {
        var oggi = DateOnly.FromDateTime(DateTime.Now);
        if (d == oggi) return "Oggi";
        if (d == oggi.AddDays(1)) return "Domani";
        var testo = $"{GiorniSettimana[(int)d.DayOfWeek]} {d.Day} {Mesi[d.Month - 1]}";
        testo = char.ToUpperInvariant(testo[0]) + testo[1..];
        return d.Year == oggi.Year ? testo : $"{testo} {d.Year}";
    }

    /// <summary>Data per i campi input type=date (aaaa-mm-gg).</summary>
    public static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
