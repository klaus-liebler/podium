using Microsoft.EntityFrameworkCore;

using Podium.Data;

using Webkern.Oberflaeche.Suche;

namespace Podium.Oberflaeche;

/// <summary>Ein Datentreffer der Alles-Suche.</summary>
public sealed record Suchtreffer(string Gruppe, string Titel, string? Zusatz, string Ziel, int Bewertung);

/// <summary>
/// Datentreffer der Alles-Suche im Dozentenbereich: Quizze, Fragen, Ordner und Auswertungen – streng nur aus dem eigenen Konto
/// (gleiche Regel wie die API: eigene Quizze ohne Papierkorb). Fehlertolerant über <see cref="Unscharf"/>. Ein Treffer auf eine Frage
/// öffnet den Editor an dieser Frage. Die Schärfe ist einstellbar (<c>Suche:Schaerfe</c> für Titel und Namen, Voreinstellung „Normal“;
/// <c>Suche:SchaerfeFragen</c> für Fragen und Antworten, Voreinstellung „Streng“, weil dort viel Text steht): Locker, Normal, Streng, Exakt.
/// </summary>
public sealed class Allessuche(IServiceScopeFactory bereiche, IConfiguration? konfiguration = null)
{
    public const string Quizze = "Quizze", Fragen = "Fragen", Ordner = "Ordner", Auswertungen = "Auswertungen";

    /// <summary>Schärfe für Quiz-, Ordner- und Auswertungstitel.</summary>
    public Schaerfe Schaerfe { get; } = Schaerfe.AusName(konfiguration?["Suche:Schaerfe"], Schaerfe.Normal);

    /// <summary>Schärfe für Fragetexte und Antworten.</summary>
    public Schaerfe SchaerfeFragen { get; } = Schaerfe.AusName(konfiguration?["Suche:SchaerfeFragen"], Schaerfe.Streng);

    /// <summary>Ziel des Quiz-Editors; <paramref name="frage"/> = Nummer der Frage (1-basiert).</summary>
    public static string EditorZiel(int quizId, int? frage = null) => frage is { } f ? $"dozent/quiz/{quizId}?frage={f}" : $"dozent/quiz/{quizId}";

    public async Task<IReadOnlyList<Suchtreffer>> SuchenAsync(string? text, int benutzerId, int jeGruppe = 5, CancellationToken abbruch = default)
    {
        if (Unscharf.Woerter(text).Count == 0)
        {
            return [];
        }

        await using var bereich = bereiche.CreateAsyncScope();
        var db = bereich.ServiceProvider.GetRequiredService<AppDb>();
        var quizze = await db.Quizzes.AsNoTracking().Where(q => q.OwnerId == benutzerId && q.DeletedUtc == null)
            .Select(q => new { q.Id, q.Title, q.Description, Ordner = db.QuizFolders.Where(f => f.Id == q.FolderId).Select(f => f.Name).FirstOrDefault() })
            .ToListAsync(abbruch);
        var ids = quizze.Select(q => q.Id).ToList();
        var fragen = await db.Questions.AsNoTracking().Where(f => ids.Contains(f.QuizId))
            .Select(f => new { f.QuizId, f.Order, f.Text, Antworten = f.Options.Select(o => o.Text).ToList() })
            .ToListAsync(abbruch);
        var ordner = await db.QuizFolders.AsNoTracking().Where(f => f.OwnerId == benutzerId).Select(f => new { f.Id, f.Name }).ToListAsync(abbruch);
        var runden = await db.GameSessions.AsNoTracking().Where(s => s.OwnerId == benutzerId).OrderByDescending(s => s.StartedUtc).Take(200)
            .Select(s => new { s.Id, s.QuizTitle, s.StartedUtc }).ToListAsync(abbruch);

        var titel = quizze.ToDictionary(q => q.Id, q => q.Title);
        var alle = new List<Suchtreffer>();
        alle.AddRange(quizze.Select(q => new Suchtreffer(Quizze, q.Title, q.Ordner is null ? null : "📁 " + q.Ordner, EditorZiel(q.Id),
            Math.Max(Unscharf.Bewertung(text, q.Title, Schaerfe), Unscharf.Bewertung(text, q.Description, Schaerfe) * 7 / 10))));
        foreach (var gruppe in fragen.GroupBy(f => f.QuizId))
        {
            var nr = 0;
            foreach (var f in gruppe.OrderBy(f => f.Order))
            {
                nr++;
                var b = Math.Max(Unscharf.Bewertung(text, Klartext(f.Text), SchaerfeFragen), Unscharf.Bewertung(text, string.Join(' ', f.Antworten), SchaerfeFragen) * 7 / 10);
                alle.Add(new Suchtreffer(Fragen, Kurz(Klartext(f.Text), 90), $"{titel[f.QuizId]} · Frage {nr}", EditorZiel(f.QuizId, nr), b));
            }
        }

        alle.AddRange(ordner.Select(o => new Suchtreffer(Ordner, o.Name, null, $"dozent/ordner/{o.Id}", Unscharf.Bewertung(text, o.Name, Schaerfe))));
        alle.AddRange(runden.Select(r => new Suchtreffer(Auswertungen, r.QuizTitle, r.StartedUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),
            $"dozent/auswertung/{r.Id}", Unscharf.Bewertung(text, r.QuizTitle, Schaerfe) * 8 / 10)));

        string[] reihenfolge = [Quizze, Fragen, Ordner, Auswertungen];
        return alle.Where(t => t.Bewertung > 0)
            .GroupBy(t => t.Gruppe)
            .OrderBy(g => Array.IndexOf(reihenfolge, g.Key))
            .SelectMany(g => g.OrderByDescending(t => t.Bewertung).ThenBy(t => t.Titel, StringComparer.CurrentCulture).Take(jeGruppe))
            .ToList();
    }

    /// <summary>Markdown-Zeichen und Bilder aus dem Fragetext entfernen (für Anzeige und Suche).</summary>
    public static string Klartext(string markdown)
    {
        var ohneBilder = System.Text.RegularExpressions.Regex.Replace(markdown ?? "", @"!\[[^\]]*\]\([^)]*\)", " ");
        var ohneZeichen = System.Text.RegularExpressions.Regex.Replace(ohneBilder, @"[*_`#>\[\]]", "");
        return System.Text.RegularExpressions.Regex.Replace(ohneZeichen, @"\s+", " ").Trim();
    }

    private static string Kurz(string text, int laenge) => text.Length <= laenge ? text : text[..(laenge - 1)].TrimEnd() + "…";
}
