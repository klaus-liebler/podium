using Podium.Oberflaeche.Layout;

using Webkern.Oberflaeche.Befehle;

namespace Podium.Auth;

/// <summary>
/// Befehle des Dozentenbereichs (webkern): Alles-Suche (Gruppe „Befehle“ vor Quizzen, Fragen und Ordnern) und Alt+Nummer für jede
/// Ansicht (Menü und Nummern in <see cref="Hauptmenue"/>). Strg+K springt in die Alles-Suche. Leinwand, Handy und Fernbedienung
/// (Lit, „/#/…“) bleiben ohne Kürzel; die Lit-Oberfläche holt ihre Nummern über <see cref="Endpunkt"/>.
/// </summary>
public static class PodiumBefehle
{
    public const string Endpunkt = "/api/webkern";

    public const string Suchfeld = "#pd-allessuche";

    public static void Registrieren(BefehlsBauer b)
    {
        ArgumentNullException.ThrowIfNull(b);
        b.Suchfeld(Suchfeld, "Strg+K");
        foreach (var p in Hauptmenue.Punkte)
        {
            b.Ansicht(p.Titel, p.Ziel, p.Stichwoerter, p.Gruppe, richtlinie: p.NurAdmin ? AuthApi.AdminPolicy : null, nummer: p.Nummer);
        }

        b.Aktion("Tastenkürzel anzeigen", "webkern:kuerzel", "tastatur kürzel tastenkürzel übersicht", "Konto");

        // Routen der Lit-Oberfläche (main.ts) ohne eigene Nummer
        b.Ausnehmen("", "Einstieg der Lit-Oberfläche (#/), leitet weiter auf /dozent")
            .Ausnehmen("folder", "leitet weiter auf /dozent/ordner/<id>")
            .Ausnehmen("session", "leitet weiter auf /dozent/auswertung/<id>")
            .Ausnehmen("music", "leitet weiter auf /dozent/musik")
            .Ausnehmen("edit", "leitet weiter auf /dozent/quiz/<id> bzw. /dozent/quiz/neu")
            .Ausnehmen("trash", "leitet weiter auf /dozent/papierkorb")
            .Ausnehmen("users", "leitet weiter auf /dozent/benutzer")
            .Ausnehmen("host", "Leinwand (Spielbereich)")
            .Ausnehmen("preview", "Szenen-Vorschau auf der Leinwand (Spielbereich)")
            .Ausnehmen("join", "Handy der Teilnehmenden (Spielbereich)")
            .Ausnehmen("ask", "anonyme Antwortseite (Spielbereich)")
            .Ausnehmen("remote", "Fernbedienung auf dem Handy der Lehrperson")
            .Ausnehmen("login", "Anmeldeseite")
            .Ausnehmen("invite", "nur über den Einladungslink mit Token")
            .Ausnehmen("shared", "Freigabelink (#/shared/<token>), leitet weiter auf /dozent/geteilt/<token>")
            .Ausnehmen("zu", "Rücksprung nach der Anmeldung auf eine Seite des Dozentenbereichs");

        // Blazor-Seiten ohne eigene Nummer
        b.Ausnehmen("/dozent/kein-zugriff", "Hinweis, wenn eine Seite nur für Admins ist");
    }
}
