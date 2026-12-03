using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Podium.Data;
using Podium.Oberflaeche;

namespace Podium.Tests;

/// <summary>Alles-Suche im Dozentenbereich: Quizze und Fragen nur aus dem eigenen Konto, ohne Papierkorb, fehlertolerant.</summary>
public sealed class AllessucheTests : IAsyncLifetime
{
    private readonly string ordner = Directory.CreateTempSubdirectory("podium-suche-").FullName;
    private ServiceProvider dienste = null!;

    public async ValueTask InitializeAsync()
    {
        var s = new ServiceCollection();
        s.AddDbContext<AppDb>(o => o.UseSqlite($"Data Source={Path.Combine(ordner, "podium.db")}"));
        dienste = s.BuildServiceProvider();
        await using var b = dienste.CreateAsyncScope();
        var db = b.ServiceProvider.GetRequiredService<AppDb>();
        await db.Database.EnsureCreatedAsync();
        db.Users.AddRange(new User { Id = 1, UserName = "anna", DisplayName = "Anna" }, new User { Id = 2, UserName = "bernd", DisplayName = "Bernd" });
        db.QuizFolders.Add(new QuizFolder { Id = 5, OwnerId = 1, Name = "Geografie 1a" });
        db.Quizzes.AddRange(
            new Quiz
            {
                Id = 10, OwnerId = 1, FolderId = 5, Title = "Europas Hauptstädte",
                Questions =
                [
                    new Question { Order = 0, Text = "Welche Stadt ist die Hauptstadt von **Frankreich**?", Options = [new AnswerOption { Text = "Paris", IsCorrect = true }, new AnswerOption { Text = "Lyon" }] },
                    new Question { Order = 1, Text = "Wie heißt die Hauptstadt von Österreich?", Options = [new AnswerOption { Text = "Wien", IsCorrect = true }] },
                ],
            },
            new Quiz { Id = 11, OwnerId = 1, Title = "Alter Entwurf Hauptstädte", DeletedUtc = DateTime.UtcNow },
            new Quiz { Id = 12, OwnerId = 2, Title = "Hauptstädte Asiens", Questions = [new Question { Text = "Hauptstadt von Japan?" }] },
            new Quiz
            {
                Id = 13, OwnerId = 1, Title = "Regelungstechnik und Python",
                Questions =
                [
                    new Question { Order = 0, Text = "Wie sieht die Sprungantwort eines PID-Reglers aus?" },
                    new Question { Order = 1, Text = "Wie sieht die Sprungantwort eines PI-Reglers aus?" },
                    new Question { Order = 2, Text = "Was ist zu tun, bevor Sie die print-Funktion nutzen dürfen?", Options = [new AnswerOption { Text = "pip install" }] },
                ],
            });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await dienste.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(ordner, recursive: true);
    }

    private Task<IReadOnlyList<Suchtreffer>> Suchen(string text, int benutzer)
        => new Allessuche(dienste.GetRequiredService<IServiceScopeFactory>()).SuchenAsync(text, benutzer, abbruch: TestContext.Current.CancellationToken);

    [Fact]
    public async Task Nur_eigene_Quizze_ohne_Papierkorb()
    {
        var treffer = await Suchen("hauptstaedte", 1);

        treffer.Where(t => t.Gruppe == Allessuche.Quizze).Select(t => t.Titel).ShouldBe(["Europas Hauptstädte"]);
        (await Suchen("japan", 1)).ShouldBeEmpty();
        (await Suchen("japan", 2)).Single().Ziel.ShouldBe("dozent/quiz/12?frage=1");
    }

    [Fact]
    public async Task Frage_oeffnet_den_Editor_an_dieser_Frage_auch_ueber_Antworten_und_mit_Tippfehler()
    {
        (await Suchen("oesterreich", 1)).Single(t => t.Gruppe == Allessuche.Fragen).Ziel.ShouldBe("dozent/quiz/10?frage=2");
        var frankreich = (await Suchen("frankrech", 1)).Single(t => t.Gruppe == Allessuche.Fragen);
        frankreich.Titel.ShouldBe("Welche Stadt ist die Hauptstadt von Frankreich?");
        frankreich.Zusatz.ShouldBe("Europas Hauptstädte · Frage 1");
        (await Suchen("wien", 1)).ShouldContain(t => t.Ziel == "dozent/quiz/10?frage=2");
        (await Suchen("geografie", 1)).Single(t => t.Gruppe == Allessuche.Ordner).Ziel.ShouldBe("dozent/ordner/5");
    }

    [Fact]
    public async Task Kurze_Suchwoerter_ohne_Tippfehler()
    {
        // „PID“ darf nicht über einen Tippfehler „PI-Regler“, „print“ oder „pip“ finden
        (await Suchen("PID", 1)).Where(t => t.Gruppe == Allessuche.Fragen).Select(t => t.Ziel).ShouldBe(["dozent/quiz/13?frage=1"]);
    }
}
