namespace CondominioDigitale.Servizi;

/// <summary>Messaggi brevi ("toast") in basso sullo schermo.</summary>
public sealed class Toast
{
    public sealed record Messaggio(Guid Id, string Testo, bool Errore);

    public List<Messaggio> Messaggi { get; } = [];
    public event Action? Cambiato;

    public void Ok(string testo) => Mostra(testo, false);
    public void Errore(string testo) => Mostra(testo, true);

    private async void Mostra(string testo, bool errore)
    {
        var m = new Messaggio(Guid.NewGuid(), testo, errore);
        Messaggi.Add(m);
        Cambiato?.Invoke();
        await Task.Delay(errore ? 5000 : 3000);
        Messaggi.Remove(m);
        Cambiato?.Invoke();
    }
}
