using Webkern.Oberflaeche.Befehle;

namespace Podium.Auth;

/// <summary>
/// Tastaturbefehle des Dozentenbereichs (webkern): Jede Ansicht hat eine feste Nummer – Alt gedrückt halten, Nummer tippen, Alt loslassen.
/// Keine Befehlssuche (Vorgabe für Podium). Die Oberfläche holt die erlaubten Nummern über <c>/api/webkern</c> und bindet
/// <c>webkern.js</c> nur in den Ansichten des Dozentenbereichs ein; Leinwand, Handy und Fernbedienung bleiben ohne Kürzel.
/// Nummern fest vergeben, nie umnummerieren.
/// </summary>
public static class PodiumBefehle
{
    public const string Endpunkt = "/api/webkern";

    public static void Registrieren(BefehlsBauer b)
    {
        ArgumentNullException.ThrowIfNull(b);
        b.Bereich("Dozentenbereich", g => g
            .Ansicht("Meine Quizze", "#/", "übersicht ordner kurse quiz", nummer: 1)
            .Formular("Neues Quiz", "#/edit/new", "quiz anlegen erstellen editor", nummer: 2)
            .Ansicht("Musik", "#/music", "musik lieder hochladen", nummer: 3)
            .Ansicht("Papierkorb", "#/trash", "gelöscht wiederherstellen", nummer: 4)
            .Ansicht("Mein Konto", "#/account", "passwort zweiter faktor passkey", nummer: 5)
            .Ansicht("Benutzer", "#/users", "konten einladungen verwalten", richtlinie: AuthApi.AdminPolicy, nummer: 6));

        // Routen der Oberfläche (main.ts) ohne eigene Nummer
        b.Ausnehmen("folder", "Ordner einer Liste (#/folder/<id>), erreichbar aus „Meine Quizze“")
            .Ausnehmen("session", "Auswertung einer Runde (#/session/<id>), erreichbar aus „Meine Quizze“")
            .Ausnehmen("host", "Leinwand (Spielbereich)")
            .Ausnehmen("preview", "Szenen-Vorschau auf der Leinwand (Spielbereich)")
            .Ausnehmen("join", "Handy der Teilnehmenden (Spielbereich)")
            .Ausnehmen("ask", "anonyme Antwortseite (Spielbereich)")
            .Ausnehmen("remote", "Fernbedienung auf dem Handy der Lehrperson")
            .Ausnehmen("login", "Anmeldeseite")
            .Ausnehmen("invite", "nur über den Einladungslink mit Token")
            .Ausnehmen("shared", "nur über den Freigabelink mit Token");
    }
}
