namespace Podium.Oberflaeche.Layout;

/// <summary>Ein Punkt des Hauptmenüs im Dozentenbereich mit fester Nummer für Alt+Nummer.</summary>
/// <param name="Ziel">Blazor-Seite („dozent/…“) oder, solange die Ansicht noch in Lit ist, deren Hash-Route („#/…“).</param>
public sealed record Menuepunkt(string Gruppe, string Titel, string Ziel, int Nummer, string Stichwoerter, bool NurAdmin = false);

/// <summary>
/// Hauptmenü des Dozentenbereichs (eine Quelle für <see cref="DozentLayout"/> und <see cref="PodiumBefehle"/>). Nummern fest vergeben,
/// nie umnummerieren: 1 Meine Quizze, 2 Neues Quiz, 3 Musik, 4 Papierkorb, 5 Mein Konto, 6 Benutzer, 7 Hilfe.
/// </summary>
public static class Hauptmenue
{
    public static IReadOnlyList<Menuepunkt> Punkte { get; } =
    [
        new("Quizze", "Meine Quizze", "dozent", 1, "übersicht ordner kurse quiz start"),
        new("Quizze", "Neues Quiz", "dozent/quiz/neu", 2, "quiz anlegen erstellen editor"),
        new("Quizze", "Papierkorb", "dozent/papierkorb", 4, "gelöscht wiederherstellen"),
        new("Unterricht", "Musik", "dozent/musik", 3, "musik lieder hochladen"),
        new("Konto", "Mein Konto", "dozent/konto", 5, "passwort zweiter faktor passkey"),
        new("Konto", "Benutzer", "dozent/benutzer", 6, "konten einladungen verwalten", NurAdmin: true),
        new("Konto", "Hilfe und Tastenkürzel", "dozent/hilfe", 7, "hilfe tastatur kürzel bedienung"),
    ];
}
