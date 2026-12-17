using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MimeKit;

namespace BudzetDomowy.Importer;

/// <summary>Plik do sprawdzenia. Wersja zmienia się, gdy plik się zmieni – wtedy czytamy go jeszcze raz.</summary>
public sealed record Plik(string Id, string Nazwa, string Wersja, object? Dane = null);

/// <summary>Skąd biorą się wyciągi. Każde źródło tylko CZYTA – nic nie usuwa ani nie zmienia.</summary>
public abstract class Zrodlo
{
    public abstract string Nazwa { get; }
    public abstract Task<List<Plik>> ListaAsync();
    public abstract Task<byte[]> PobierzAsync(Plik p);
}

/// <summary>
/// Folder „Wyciagi” na Dysku Google, czytany kontem usługi (tylko odczyt).
/// Folder trzeba udostępnić adresowi konta usługi (rola „Przeglądający”).
/// </summary>
public sealed class ZrodloDysk : Zrodlo
{
    private readonly DriveService _drive;
    private readonly string _folder;
    public override string Nazwa => "Dysk";

    public ZrodloDysk(string plikKlucza, string folder)
    {
        _folder = folder;
#pragma warning disable CS0618 // FromFile: plik klucza jest nasz, montowany tylko do odczytu
        var cred = GoogleCredential.FromFile(plikKlucza).CreateScoped(DriveService.ScopeConstants.DriveReadonly);
#pragma warning restore CS0618
        _drive = new DriveService(new BaseClientService.Initializer { HttpClientInitializer = cred, ApplicationName = "budzet-importer" });
    }

    public override async Task<List<Plik>> ListaAsync()
    {
        var wynik = new List<Plik>();
        string? strona = null;
        do
        {
            var q = _drive.Files.List();
            q.Q = $"'{_folder}' in parents and trashed = false and mimeType != 'application/vnd.google-apps.folder'";
            q.Fields = "nextPageToken, files(id, name, md5Checksum, modifiedTime)";
            q.PageSize = 200;
            q.PageToken = strona;
            var r = await q.ExecuteAsync();
            foreach (var f in r.Files)
                if (f.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                    wynik.Add(new Plik(f.Id, f.Name, f.Md5Checksum ?? f.ModifiedTimeDateTimeOffset?.ToString("O") ?? ""));
            strona = r.NextPageToken;
        } while (strona != null);
        return wynik;
    }

    public override async Task<byte[]> PobierzAsync(Plik p)
    {
        using var ms = new MemoryStream();
        await _drive.Files.Get(p.Id).DownloadAsync(ms);
        return ms.ToArray();
    }
}

/// <summary>
/// Gmail przez IMAP (hasło aplikacji Google). Szuka wiadomości z ostatnich N dni z załącznikami:
/// CSV (np. historia rachunku wysłana sobie mailem) oraz od VeloBanku i mBanku – ZIP z wyciągiem PDF (VeloBank, hasło
/// do odszyfrowania dokumentów) i dzienne powiadomienie .htm (mBank). Skrzynkę otwiera tylko do odczytu, niczego nie oznacza.
/// </summary>
public sealed class ZrodloGmail : Zrodlo
{
    private readonly string _login, _haslo;
    private readonly int _dni;
    private readonly string[] _foldery;
    public override string Nazwa => "Gmail";

    /// <param name="foldery">
    /// Foldery (etykiety) IMAP do przeszukania. Puste = folder „Wszystkie”, a gdy konto go nie udostępnia przez IMAP – tylko INBOX.
    /// Maile, którym filtr w Gmailu zdejmuje „Odebrane” i nakłada etykietę (np. powiadomienia mBanku), leżą poza INBOX,
    /// więc przy ukrytym folderze „Wszystkie” trzeba wskazać ich etykietę (zmienna GMAIL_FOLDERY, po przecinku).
    /// </param>
    public ZrodloGmail(string login, string haslo, int dni, string[]? foldery = null)
    { _login = login; _haslo = haslo; _dni = dni; _foldery = foldery ?? []; }

    private async Task<ImapClient> PolaczAsync()
    {
        var c = new ImapClient();
        await c.ConnectAsync("imap.gmail.com", 993, MailKit.Security.SecureSocketOptions.SslOnConnect);
        await c.AuthenticateAsync(_login, _haslo);
        return c;
    }

    private IEnumerable<string> NazwyFolderow(ImapClient c)
    {
        if (_foldery.Length > 0) return _foldery;
        // „Wszystkie” obejmuje też przeniesione do etykiet i archiwum – o ile Gmail udostępnia go przez IMAP
        return [(c.GetFolder(SpecialFolder.All) ?? c.Inbox).FullName];
    }

    private static async Task<IMailFolder> OtworzAsync(ImapClient c, string nazwa)
    {
        var f = string.Equals(nazwa, "INBOX", StringComparison.OrdinalIgnoreCase) ? c.Inbox : await c.GetFolderAsync(nazwa);
        await f.OpenAsync(FolderAccess.ReadOnly);
        return f;
    }

    public override async Task<List<Plik>> ListaAsync()
    {
        using var c = await PolaczAsync();
        var wynik = new Dictionary<string, Plik>();   // ta sama wiadomość może leżeć w kilku folderach (etykietach)
        foreach (var nazwaFolderu in NazwyFolderow(c))
        {
            var f = await OtworzAsync(c, nazwaFolderu);
            // Gmail rozumie własną składnię wyszukiwania (X-GM-RAW)
            var ids = await f.SearchAsync(SearchQuery.GMailRawSearch(
                $"newer_than:{_dni}d (filename:csv OR ((filename:zip OR filename:htm OR filename:html) (from:velobank.pl OR from:mbank.pl)))"));
            if (ids.Count == 0) continue;
            var info = await f.FetchAsync(ids, MessageSummaryItems.UniqueId | MessageSummaryItems.BodyStructure | MessageSummaryItems.GMailMessageId);
            foreach (var m in info)
                foreach (var a in m.Attachments.OfType<BodyPartBasic>())
                {
                    string nazwa = a.FileName ?? "";
                    if (!new[] { ".csv", ".zip", ".htm", ".html" }.Any(r => nazwa.EndsWith(r, StringComparison.OrdinalIgnoreCase))) continue;
                    // id wiadomości w Gmailu jest stałe (także po przeniesieniu do innej etykiety)
                    string id = $"{m.GMailMessageId:x}/{a.PartSpecifier}";
                    wynik.TryAdd(id, new Plik(id, nazwa, "1", (nazwaFolderu, m.UniqueId, (BodyPart)a)));
                }
        }
        await c.DisconnectAsync(true);
        return wynik.Values.ToList();
    }

    public override async Task<byte[]> PobierzAsync(Plik p)
    {
        var (folder, uid, czesc) = ((string, UniqueId, BodyPart))p.Dane!;
        using var c = await PolaczAsync();
        var f = await OtworzAsync(c, folder);
        var part = (MimePart)await f.GetBodyPartAsync(uid, czesc);
        using var ms = new MemoryStream();
        if (part.Content is null) throw new InvalidOperationException("pusty załącznik");
        await part.Content.DecodeToAsync(ms);
        await c.DisconnectAsync(true);
        return ms.ToArray();
    }
}
