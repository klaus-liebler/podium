using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Podium.Auth;
using Podium.Data;
using Podium.Game;

namespace Podium.Music;

/// <summary>
/// Musikmanager: Jede:r Dozierende wählt pro Spielabschnitt (Warteraum, Fragestellung, Lösung &amp; Statistik, Siegerehrung)
/// Stücke aus den mitgelieferten Titeln oder lädt eigene Dateien hoch. Leere Auswahl = Standard der jeweiligen 3D-Welt.
/// Verweise: "b:&lt;datei&gt;" = mitgeliefert (public/music), "u:&lt;id&gt;" = eigener Upload.
/// </summary>
public static partial class MusicApi
{
    public static readonly string[] Slots = ["lobby", "question", "reveal", "podium"];
    public const long MaxFile = 30_000_000;          // je Datei
    const long MaxTotal = 400_000_000;        // je Konto
    const int MaxFiles = 60;

    public static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp3"] = "audio/mpeg", [".ogg"] = "audio/ogg", [".oga"] = "audio/ogg", [".opus"] = "audio/ogg",
        [".m4a"] = "audio/mp4", [".aac"] = "audio/aac", [".wav"] = "audio/wav", [".flac"] = "audio/flac", [".webm"] = "audio/webm",
    };

    [GeneratedRegex(@"^[a-f0-9]{32}\.[a-z0-9]{2,5}$")] private static partial Regex StoredName();

    public static string Dir(IConfiguration cfg, string dbPath)
    {
        var d = cfg["MusicPath"] ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dbPath))!, "musik");
        Directory.CreateDirectory(d);
        return d;
    }

    public record Selection(List<string>? Lobby, List<string>? Question, List<string>? Reveal, List<string>? Podium);
    public record UploadDto(int Id, string Title, string FileName, string Url, long Size, double? Start, double? IntroEnd, DateTime CreatedUtc);
    public record UploadPatch(string? Title, double? Start, double? IntroEnd);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Selection ReadSelection(string? json)
    {
        try { return JsonSerializer.Deserialize<Selection>(string.IsNullOrWhiteSpace(json) ? "{}" : json, Json) ?? new(null, null, null, null); }
        catch (JsonException) { return new(null, null, null, null); }
    }

    /// <summary>Nur mitgelieferte Stücke und eigene Uploads des Kontos zulassen</summary>
    public static async Task<Selection> CleanSelection(AppDb db, int ownerId, Selection sel)
    {
        var mine = (await db.MusicUploads.Where(m => m.OwnerId == ownerId).Select(m => m.Id).ToListAsync()).Select(i => "u:" + i).ToHashSet();
        List<string> Clean(List<string>? l) => (l ?? []).Where(r => r.StartsWith("b:") ? r.Length < 120 && !r.Contains('/') && !r.Contains('\\') : mine.Contains(r))
            .Distinct().Take(40).ToList();
        return new Selection(Clean(sel.Lobby), Clean(sel.Question), Clean(sel.Reveal), Clean(sel.Podium));
    }

    public static UploadDto Dto(MusicUpload u) => new(u.Id, u.Title, u.FileName, $"api/music/f/{u.StoredName}", u.Size, u.StartSec, u.IntroEndSec, u.CreatedUtc);

    /// <summary>Uploads + Auswahl eines Kontos (für Dozentenbereich und Leinwand)</summary>
    static async Task<object> Config(AppDb db, int ownerId)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == ownerId);
        var uploads = await db.MusicUploads.AsNoTracking().Where(m => m.OwnerId == ownerId).OrderBy(m => m.Title).ToListAsync();
        return new { uploads = uploads.Select(Dto), selection = ReadSelection(user?.MusicJson) };
    }

    public static void MapMusic(this RouteGroupBuilder api, string dir)
    {
        // Leinwand: Musik des Spiel-Besitzers (ausgewiesen über den geheimen Host-Schlüssel, ohne Anmeldung)
        api.MapGet("/games/{pin}/music", async (string pin, string key, GameManager games, AppDb db) =>
        {
            var g = games.Get(pin);
            if (g == null || !string.Equals(g.HostKey, key, StringComparison.Ordinal)) return Results.NotFound();
            if (g.OwnerId is not int id) return Results.Ok(new { uploads = Array.Empty<object>(), selection = new { } });
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            var uploads = await db.MusicUploads.AsNoTracking().Where(m => m.OwnerId == id).OrderBy(m => m.Title).ToListAsync();
            // eigene Musik des Quiz ersetzt die Auswahl des Kontos je Abschnitt (leere Abschnitte: Auswahl des Kontos)
            var acc = ReadSelection(user?.MusicJson);
            var quiz = string.IsNullOrWhiteSpace(g.MusicJson) ? null : ReadSelection(g.MusicJson);
            static List<string>? Pick(List<string>? q, List<string>? a) => q is { Count: > 0 } ? q : a;
            var sel = quiz == null ? acc : new Selection(Pick(quiz.Lobby, acc.Lobby), Pick(quiz.Question, acc.Question), Pick(quiz.Reveal, acc.Reveal), Pick(quiz.Podium, acc.Podium));
            return Results.Ok(new { uploads = uploads.Select(Dto), selection = sel });
        });

        // Audiodateien: nicht aufzählbarer Zufallsname, Range-Anfragen (Spulen) werden unterstützt
        api.MapGet("/music/f/{name}", (string name, HttpContext ctx) =>
        {
            if (!StoredName().IsMatch(name)) return Results.NotFound();
            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=604800";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(path, Types.GetValueOrDefault(Path.GetExtension(name), "application/octet-stream"), enableRangeProcessing: true);
        });

        var my = api.MapGroup("/music").RequireAuthorization();
        my.MapGet("", async (AppDb db, ClaimsPrincipal u) => Results.Ok(await Config(db, u.UserId())));

        my.MapPut("/selection", async (Selection sel, AppDb db, ClaimsPrincipal u) => Results.Ok(await AuswahlSpeichernAsync(db, u.UserId(), sel)));

        // Eigene Musik je Quiz: selection = null bedeutet „Auswahl des Kontos“
        my.MapGet("/quiz/{qid:int}", async (int qid, AppDb db, ClaimsPrincipal u) =>
        {
            var id = u.UserId();
            var q = await db.Quizzes.AsNoTracking().Where(x => x.Id == qid && x.OwnerId == id).Select(x => new { x.Title, x.MusicJson }).FirstOrDefaultAsync();
            if (q == null) return Results.NotFound();
            return Results.Ok(new { q.Title, selection = string.IsNullOrWhiteSpace(q.MusicJson) ? null : ReadSelection(q.MusicJson) });
        });
        my.MapPut("/quiz/{qid:int}", async (int qid, Selection? sel, AppDb db, ClaimsPrincipal u) =>
        {
            var (gefunden, auswahl) = await QuizAuswahlSpeichernAsync(db, u.UserId(), qid, sel);
            return gefunden ? Results.Ok(new { selection = auswahl }) : Results.NotFound();
        });

        my.MapPost("/uploads", async (IFormFileCollection files, AppDb db, ClaimsPrincipal u) =>
        {
            var (fehler, added) = await HochladenAsync(db, u.UserId(), dir, files.Select(f => new Hochladedatei(f.FileName, f.Length, f.OpenReadStream)));
            return fehler is null ? Results.Ok(added) : Results.BadRequest(new { error = fehler });
        }).DisableAntiforgery() // Cookie ist SameSite=Strict
          .WithMetadata(new RequestSizeLimitAttribute(MaxFile * 4 + 1_000_000))
          .WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxFile * 4 + 1_000_000 });

        my.MapPut("/uploads/{uid:int}", async (int uid, UploadPatch p, AppDb db, ClaimsPrincipal u)
            => await AendernAsync(db, u.UserId(), uid, p) is { } dto ? Results.Ok(dto) : Results.NotFound());

        my.MapDelete("/uploads/{uid:int}", async (int uid, AppDb db, ClaimsPrincipal u) =>
        {
            await LoeschenAsync(db, u.UserId(), dir, uid);
            return Results.NoContent();
        });
    }

    /// <summary>Eine hochgeladene Datei (API: Formular, Dozentenbereich: Blazor-Dateiauswahl).</summary>
    public sealed record Hochladedatei(string Name, long Laenge, Func<Stream> Oeffnen);

    /// <summary>Eigene Stücke speichern (Endung, Größe, Anzahl und Speicherplatz je Konto geprüft); Fehlertext oder die neuen Stücke.</summary>
    public static async Task<(string? Fehler, List<UploadDto> Neu)> HochladenAsync(AppDb db, int ownerId, string dir, IEnumerable<Hochladedatei> dateien)
    {
        var liste = dateien.ToList();
        if (liste.Count == 0) return ("Keine Datei gewählt.", []);
        var have = await db.MusicUploads.Where(m => m.OwnerId == ownerId).Select(m => m.Size).ToListAsync();
        long total = have.Sum();
        var added = new List<UploadDto>();
        foreach (var f in liste)
        {
            var ext = Path.GetExtension(f.Name).ToLowerInvariant();
            if (!Types.ContainsKey(ext)) return ($"„{f.Name}“: unterstützt werden {string.Join(", ", Types.Keys)}.", added);
            if (f.Laenge > MaxFile) return ($"„{f.Name}“ ist zu groß (max. {MaxFile / 1_000_000} MB).", added);
            if (have.Count + added.Count >= MaxFiles) return ($"Höchstens {MaxFiles} eigene Stücke.", added);
            if (total + f.Laenge > MaxTotal) return ($"Speicherplatz erschöpft (max. {MaxTotal / 1_000_000} MB je Konto).", added);
            var stored = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + ext;
            await using (var ziel = File.Create(Path.Combine(dir, stored)))
            await using (var quelle = f.Oeffnen())
                await quelle.CopyToAsync(ziel);
            var title = Path.GetFileNameWithoutExtension(f.Name).Replace('_', ' ').Trim();
            var m = new MusicUpload { OwnerId = ownerId, Title = title.Length > 100 ? title[..100] : title, FileName = Path.GetFileName(f.Name), StoredName = stored, Size = f.Laenge };
            db.MusicUploads.Add(m);
            await db.SaveChangesAsync();
            total += f.Laenge;
            added.Add(Dto(m));
        }
        return (null, added);
    }

    /// <summary>Titel, Startsekunde und Intro-Ende eines eigenen Stücks ändern.</summary>
    public static async Task<UploadDto?> AendernAsync(AppDb db, int ownerId, int uid, UploadPatch p)
    {
        var m = await db.MusicUploads.FirstOrDefaultAsync(x => x.Id == uid && x.OwnerId == ownerId);
        if (m == null) return null;
        if (p.Title is { } t && t.Trim().Length > 0) m.Title = t.Trim().Length > 100 ? t.Trim()[..100] : t.Trim();
        m.StartSec = p.Start is > 0 and < 3600 ? p.Start : null;
        m.IntroEndSec = p.IntroEnd is > 0 and < 3600 ? p.IntroEnd : null;
        await db.SaveChangesAsync();
        return Dto(m);
    }

    /// <summary>Eigenes Stück löschen, auch aus der Auswahl des Kontos.</summary>
    public static async Task LoeschenAsync(AppDb db, int ownerId, string dir, int uid)
    {
        var m = await db.MusicUploads.FirstOrDefaultAsync(x => x.Id == uid && x.OwnerId == ownerId);
        if (m == null) return;
        db.MusicUploads.Remove(m);
        var user = await db.Users.FirstAsync(x => x.Id == ownerId);
        var sel = ReadSelection(user.MusicJson);
        List<string>? Drop(List<string>? l) => l?.Where(r => r != "u:" + uid).ToList();
        user.MusicJson = JsonSerializer.Serialize(new Selection(Drop(sel.Lobby), Drop(sel.Question), Drop(sel.Reveal), Drop(sel.Podium)), Json);
        await db.SaveChangesAsync();
        try { File.Delete(Path.Combine(dir, m.StoredName)); } catch (IOException) { /* evtl. gerade in Wiedergabe – bleibt als Waise liegen */ }
    }

    /// <summary>Auswahl des Kontos speichern (bereinigt).</summary>
    public static async Task<Selection> AuswahlSpeichernAsync(AppDb db, int ownerId, Selection sel)
    {
        var clean = await CleanSelection(db, ownerId, sel);
        var user = await db.Users.FirstAsync(x => x.Id == ownerId);
        user.MusicJson = JsonSerializer.Serialize(clean, Json);
        await db.SaveChangesAsync();
        return clean;
    }

    /// <summary>Eigene Auswahl eines Quiz speichern (leer = Auswahl des Kontos gilt).</summary>
    public static async Task<(bool Gefunden, Selection? Auswahl)> QuizAuswahlSpeichernAsync(AppDb db, int ownerId, int qid, Selection? sel)
    {
        var q = await db.Quizzes.FirstOrDefaultAsync(x => x.Id == qid && x.OwnerId == ownerId);
        if (q == null) return (false, null);
        var clean = sel == null ? null : await CleanSelection(db, ownerId, sel);
        q.MusicJson = clean == null || new[] { clean.Lobby, clean.Question, clean.Reveal, clean.Podium }.All(l => l is not { Count: > 0 })
            ? "" : JsonSerializer.Serialize(clean, Json);
        await db.SaveChangesAsync();
        return (true, q.MusicJson == "" ? null : clean);
    }
}
