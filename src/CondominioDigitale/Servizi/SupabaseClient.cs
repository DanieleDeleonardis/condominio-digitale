using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CondominioDigitale.Modelli;
using Microsoft.JSInterop;

namespace CondominioDigitale.Servizi;

/// <summary>
/// Client minimo per Supabase, scritto su HttpClient:
///  • Auth   → /auth/v1  (iscrizione, accesso, recupero password, rinnovo token)
///  • REST   → /rest/v1  (tabelle e funzioni RPC, protette da RLS)
/// Usa solo la chiave pubblica. La sessione resta nel localStorage del telefono.
/// </summary>
public sealed class SupabaseClient(HttpClient http, SupabaseOpzioni opzioni, IJSRuntime js)
{
    private const string ChiaveArchivio = "cd.sessione";
    private readonly SemaphoreSlim _rinnovo = new(1, 1);

    public SessioneAuth? Sessione { get; private set; }
    public bool Configurato => opzioni.Configurato;

    private string Base => opzioni.Url.TrimEnd('/');

    // =================================================================
    //  AUTH
    // =================================================================

    /// <summary>Iscrizione. Ritorna true se l'account è già attivo, false se serve confermare l'email.</summary>
    public async Task<bool> IscriviAsync(string email, string password, object datiProfilo, string redirect)
    {
        var url = $"{Base}/auth/v1/signup?redirect_to={Uri.EscapeDataString(redirect)}";
        using var risposta = await InviaAsync(HttpMethod.Post, url,
            new { email, password, data = datiProfilo }, autenticato: false);
        var corpo = await LeggiAsync<JsonElement>(risposta);

        if (corpo.TryGetProperty("access_token", out _))
        {
            await SalvaSessioneAsync(corpo.Deserialize<SessioneAuth>(Json.Opzioni)!);
            return true;
        }
        return false;
    }

    public async Task AccediAsync(string email, string password)
    {
        using var risposta = await InviaAsync(HttpMethod.Post, $"{Base}/auth/v1/token?grant_type=password",
            new { email, password }, autenticato: false);
        await SalvaSessioneAsync((await LeggiAsync<SessioneAuth>(risposta))!);
    }

    public async Task RecuperaPasswordAsync(string email, string redirect)
    {
        var url = $"{Base}/auth/v1/recover?redirect_to={Uri.EscapeDataString(redirect)}";
        using var _ = await InviaAsync(HttpMethod.Post, url, new { email }, autenticato: false);
    }

    public async Task CambiaPasswordAsync(string nuovaPassword)
    {
        using var _ = await InviaAsync(HttpMethod.Put, $"{Base}/auth/v1/user", new { password = nuovaPassword });
    }

    public async Task EsciAsync()
    {
        try
        {
            if (Sessione is not null)
            {
                using var _ = await InviaAsync(HttpMethod.Post, $"{Base}/auth/v1/logout?scope=local", null);
            }
        }
        catch
        {
            // Anche se la rete non risponde, la sessione locale va cancellata.
        }
        await CancellaSessioneAsync();
    }

    /// <summary>Usata quando si arriva da un link email (#access_token=...).</summary>
    public async Task ImpostaSessioneDaLinkAsync(string accessToken, string refreshToken, int expiresIn)
    {
        var provvisoria = new SessioneAuth
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresIn = expiresIn,
            ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + expiresIn,
        };
        Sessione = provvisoria;
        using var risposta = await InviaAsync(HttpMethod.Get, $"{Base}/auth/v1/user", null);
        provvisoria.User = await LeggiAsync<UtenteAuth>(risposta);
        await SalvaSessioneAsync(provvisoria);
    }

    public async Task CaricaSessioneSalvataAsync()
    {
        var testo = await js.InvokeAsync<string?>("localStorage.getItem", ChiaveArchivio);
        if (string.IsNullOrEmpty(testo)) return;
        try
        {
            Sessione = JsonSerializer.Deserialize<SessioneAuth>(testo, Json.Opzioni);
            if (Sessione?.User is null) { await CancellaSessioneAsync(); return; }
            await TokenValidoAsync();
        }
        catch (ErroreSupabase e) when (e.StatoHttp is >= 400 and < 500)
        {
            await CancellaSessioneAsync();   // refresh token non più valido
        }
        catch (JsonException)
        {
            await CancellaSessioneAsync();
        }
    }

    // Per il realtime (WebSocket): indirizzo del progetto, chiave pubblica e token dell'utente.
    public string UrlProgetto => Base;
    public string ChiavePubblica => opzioni.ChiavePubblica;
    public Task<string?> TokenAsync() => TokenValidoAsync();

    /// <summary>Access token valido, rinnovato se sta per scadere.</summary>
    private async Task<string?> TokenValidoAsync()
    {
        if (Sessione is null) return null;
        if (!Sessione.InScadenza) return Sessione.AccessToken;

        await _rinnovo.WaitAsync();
        try
        {
            if (Sessione is null) return null;
            if (!Sessione.InScadenza) return Sessione.AccessToken;

            using var richiesta = new HttpRequestMessage(HttpMethod.Post, $"{Base}/auth/v1/token?grant_type=refresh_token")
            {
                Content = JsonContent.Create(new { refresh_token = Sessione.RefreshToken }, options: Json.Opzioni),
            };
            richiesta.Headers.Add("apikey", opzioni.ChiavePubblica);
            using var risposta = await EseguiAsync(richiesta);
            await VerificaAsync(risposta);
            await SalvaSessioneAsync((await LeggiAsync<SessioneAuth>(risposta))!);
            return Sessione!.AccessToken;
        }
        finally
        {
            _rinnovo.Release();
        }
    }

    private async Task SalvaSessioneAsync(SessioneAuth s)
    {
        if (s.ExpiresAt == 0) s.ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + s.ExpiresIn;
        Sessione = s;
        await js.InvokeVoidAsync("localStorage.setItem", ChiaveArchivio, JsonSerializer.Serialize(s, Json.Opzioni));
    }

    private async Task CancellaSessioneAsync()
    {
        Sessione = null;
        await js.InvokeVoidAsync("localStorage.removeItem", ChiaveArchivio);
    }

    // =================================================================
    //  REST (PostgREST)
    // =================================================================

    /// <summary>GET /rest/v1/{percorso}, es. "profili?select=id,nome&amp;stato=eq.attivo".</summary>
    public async Task<List<T>> SelezionaAsync<T>(string percorso)
    {
        using var risposta = await InviaAsync(HttpMethod.Get, $"{Base}/rest/v1/{percorso}", null);
        return await LeggiAsync<List<T>>(risposta) ?? [];
    }

    public async Task<T?> SelezionaUnoAsync<T>(string percorso) where T : class
        => (await SelezionaAsync<T>(percorso)).FirstOrDefault();

    public async Task<List<T>> InserisciAsync<T>(string tabella, object riga)
    {
        using var risposta = await InviaAsync(HttpMethod.Post, $"{Base}/rest/v1/{tabella}", riga,
            prefer: "return=representation");
        return await LeggiAsync<List<T>>(risposta) ?? [];
    }

    public async Task InserisciAsync(string tabella, object riga)
    {
        using var _ = await InviaAsync(HttpMethod.Post, $"{Base}/rest/v1/{tabella}", riga, prefer: "return=minimal");
    }

    /// <summary>PATCH con filtro, es. ("profili?id=eq.…", new { nome = "…" }). Ritorna le righe toccate.</summary>
    public async Task<int> AggiornaAsync(string percorsoConFiltro, object valori)
    {
        using var risposta = await InviaAsync(HttpMethod.Patch, $"{Base}/rest/v1/{percorsoConFiltro}", valori,
            prefer: "return=minimal, count=exact");
        return ContaRighe(risposta);
    }

    public async Task<int> EliminaAsync(string percorsoConFiltro)
    {
        using var risposta = await InviaAsync(HttpMethod.Delete, $"{Base}/rest/v1/{percorsoConFiltro}", null,
            prefer: "return=minimal, count=exact");
        return ContaRighe(risposta);
    }

    public async Task<T?> RpcAsync<T>(string funzione, object? argomenti = null)
    {
        using var risposta = await InviaAsync(HttpMethod.Post, $"{Base}/rest/v1/rpc/{funzione}", argomenti ?? new { });
        if (risposta.StatusCode == HttpStatusCode.NoContent) return default;
        return await LeggiAsync<T>(risposta);
    }

    public async Task RpcAsync(string funzione, object? argomenti = null)
    {
        using var _ = await InviaAsync(HttpMethod.Post, $"{Base}/rest/v1/rpc/{funzione}", argomenti ?? new { });
    }

    private static async Task<T?> LeggiAsync<T>(HttpResponseMessage risposta)
    {
        try
        {
            return await risposta.Content.ReadFromJsonAsync<T>(Json.Opzioni);
        }
        catch (JsonException)
        {
            throw new ErroreSupabase("Risposta inattesa dal server. Riprova tra poco.", "json");
        }
    }

    private static int ContaRighe(HttpResponseMessage r)
    {
        // Content-Range: 0-0/1  oppure  */0
        if (r.Content.Headers.TryGetValues("Content-Range", out var v) || r.Headers.TryGetValues("Content-Range", out v))
        {
            var totale = v.FirstOrDefault()?.Split('/').LastOrDefault();
            if (int.TryParse(totale, out var n)) return n;
        }
        return -1;
    }

    // =================================================================
    //  STORAGE (/storage/v1) — bucket privati, protetti dalle policy su storage.objects
    // =================================================================

    public async Task CaricaFileAsync(string bucket, string percorso, byte[] dati, string tipo)
    {
        using var _ = await InviaAsync(HttpMethod.Post, $"{Base}/storage/v1/object/{bucket}/{percorso}", null,
            contenuto: () =>
            {
                var c = new ByteArrayContent(dati);
                c.Headers.ContentType = new(tipo);
                return c;
            });
    }

    /// <summary>Indirizzi temporanei (firmati) per mostrare file privati. Chiave: percorso, valore: URL.</summary>
    public async Task<Dictionary<string, string>> FirmaFileAsync(string bucket, IReadOnlyCollection<string> percorsi, int secondi = 3600)
    {
        if (percorsi.Count == 0) return [];
        using var risposta = await InviaAsync(HttpMethod.Post, $"{Base}/storage/v1/object/sign/{bucket}",
            // JsonObject: i nomi restano così come sono (l'API Storage vuole "expiresIn", non "expires_in").
            new System.Text.Json.Nodes.JsonObject
            {
                ["expiresIn"] = secondi,
                ["paths"] = new System.Text.Json.Nodes.JsonArray(percorsi.Select(p => (System.Text.Json.Nodes.JsonNode?)p).ToArray()),
            });
        var righe = await LeggiAsync<List<JsonElement>>(risposta) ?? [];
        var esito = new Dictionary<string, string>();
        foreach (var r in righe)
        {
            var percorso = Leggi(r, "path");
            var url = Leggi(r, "signedURL") ?? Leggi(r, "signedUrl");
            if (percorso is not null && !string.IsNullOrEmpty(url))
                esito[percorso] = url.StartsWith("http") ? url : $"{Base}/storage/v1{url}";
        }
        return esito;
    }

    /// <summary>Nomi dei file dentro una cartella del bucket (senza la cartella).</summary>
    public async Task<List<string>> ElencaFileAsync(string bucket, string cartella)
    {
        using var risposta = await InviaAsync(HttpMethod.Post, $"{Base}/storage/v1/object/list/{bucket}",
            new { prefix = cartella, limit = 1000, offset = 0 });
        var righe = await LeggiAsync<List<JsonElement>>(risposta) ?? [];
        return righe.Select(r => Leggi(r, "name")).Where(n => !string.IsNullOrEmpty(n)).Select(n => n!).ToList();
    }

    public async Task EliminaFileAsync(string bucket, IReadOnlyCollection<string> percorsi)
    {
        if (percorsi.Count == 0) return;
        using var _ = await InviaAsync(HttpMethod.Delete, $"{Base}/storage/v1/object/{bucket}", new { prefixes = percorsi });
    }

    /// <summary>Cancella tutte le foto caricate da un utente (prima di eliminarne l'account).</summary>
    public async Task EliminaFotoUtenteAsync(Guid utente)
    {
        var nomi = await ElencaFileAsync("foto", utente.ToString());
        await EliminaFileAsync("foto", nomi.Select(n => $"{utente}/{n}").ToList());
        await EliminaAsync($"segnalazioni_foto?caricata_da=eq.{utente}");
    }

    // =================================================================
    //  HTTP
    // =================================================================

    private async Task<HttpResponseMessage> InviaAsync(HttpMethod metodo, string url, object? corpo,
        bool autenticato = true, string? prefer = null, bool riprova = true, Func<HttpContent>? contenuto = null)
    {
        if (!Configurato)
            throw new ErroreSupabase("L'app non è ancora collegata a Supabase: compila wwwroot/appsettings.json.");

        var richiesta = new HttpRequestMessage(metodo, url);
        richiesta.Headers.Add("apikey", opzioni.ChiavePubblica);
        if (autenticato)
        {
            var token = await TokenValidoAsync() ?? throw new ErroreSupabase("La sessione è scaduta. Accedi di nuovo.", "no_session", 401);
            richiesta.Headers.Authorization = new("Bearer", token);
        }
        if (prefer is not null) richiesta.Headers.TryAddWithoutValidation("Prefer", prefer);
        if (contenuto is not null)
            richiesta.Content = contenuto();
        else if (corpo is not null)
            richiesta.Content = new StringContent(JsonSerializer.Serialize(corpo, Json.Opzioni), Encoding.UTF8, "application/json");

        var risposta = await EseguiAsync(richiesta);

        // Token scaduto lato server (es. telefono con l'ora sbagliata): rinnova e riprova una volta.
        if (risposta.StatusCode == HttpStatusCode.Unauthorized && autenticato && riprova && Sessione is not null)
        {
            risposta.Dispose();
            Sessione.ExpiresAt = 0;
            return await InviaAsync(metodo, url, corpo, autenticato, prefer, riprova: false, contenuto);
        }

        await VerificaAsync(risposta);
        return risposta;
    }

    private async Task<HttpResponseMessage> EseguiAsync(HttpRequestMessage richiesta)
    {
        try
        {
            return await http.SendAsync(richiesta);
        }
        catch (HttpRequestException)
        {
            throw new ErroreSupabase("Connessione non disponibile. Controlla la rete e riprova.", "rete");
        }
    }

    private static async Task VerificaAsync(HttpResponseMessage risposta)
    {
        if (risposta.IsSuccessStatusCode) return;

        string? codice = null, messaggio = null;
        try
        {
            var e = await risposta.Content.ReadFromJsonAsync<JsonElement>();
            codice = Leggi(e, "error_code") ?? Leggi(e, "code") ?? Leggi(e, "error");
            messaggio = Leggi(e, "message") ?? Leggi(e, "msg") ?? Leggi(e, "error_description");
        }
        catch
        {
            // corpo non JSON
        }
        var stato = (int)risposta.StatusCode;
        risposta.Dispose();
        if (stato == 429) codice ??= "over_request_rate_limit";
        throw new ErroreSupabase(ErroreSupabase.Traduci(codice, messaggio), codice, stato);
    }

    private static string? Leggi(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()
            : null;
}
