using CondominioDigitale.Modelli;

namespace CondominioDigitale.Servizi;

/// <summary>
/// Trasforma gli eventi del calendario (con le loro ripetizioni) in date concrete,
/// e assegna il turno: la data numero k di un evento tocca all'interno turno[k % n].
/// </summary>
public static class Ricorrenze
{
    public sealed record Data(DateOnly Giorno, Evento Evento, string? Interno);

    public static IEnumerable<Data> Espandi(IEnumerable<Evento> eventi, DateOnly da, DateOnly a)
    {
        var tutte = new List<Data>();
        foreach (var e in eventi)
        {
            for (var k = 0; k < 2000; k++)
            {
                var giorno = e.Ripeti switch
                {
                    "settimana" => e.Giorno.AddDays(7 * k),
                    "due_settimane" => e.Giorno.AddDays(14 * k),
                    "mese" => e.Giorno.AddMonths(k),
                    _ => e.Giorno,
                };
                if (giorno > a || (e.FinoAl is { } fine && giorno > fine)) break;
                if (giorno >= da)
                {
                    var interno = e.Turno is { Length: > 0 } t ? t[k % t.Length] : null;
                    tutte.Add(new Data(giorno, e, interno));
                }
                if (e.Ripeti == "mai") break;
            }
        }
        return tutte.OrderBy(d => d.Giorno).ThenBy(d => d.Evento.Ora ?? "99").ThenBy(d => d.Evento.Titolo);
    }

    public static DateOnly Oggi => DateOnly.FromDateTime(DateTime.Now);
}
