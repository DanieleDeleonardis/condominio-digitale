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
}
