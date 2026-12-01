using System.Globalization;
using System.Text.Json;

namespace Podium.Oberflaeche.Editor;

/// <summary>Eine Antwort bzw. ein Element (Reihenfolge) im Editor; <see cref="Schluessel"/> hält die Zeile beim Umsortieren stabil.</summary>
public sealed class EditorAntwort
{
    public Guid Schluessel { get; } = Guid.NewGuid();

    public string Text { get; set; } = "";

    public bool Richtig { get; set; }
}

/// <summary>Eine Frage im Editor (veränderlich), Typen wie <see cref="Data.QuestionKinds"/>; „Wahr/Falsch“ ist eine Auswahl mit zwei festen Antworten.</summary>
public sealed class EditorFrage
{
    public static readonly int[] Zeiten = [5, 10, 15, 20, 30, 45, 60, 90, 120, 180, 240];

    public Guid Schluessel { get; } = Guid.NewGuid();

    public string Text { get; set; } = "";

    public string Art { get; set; } = "choice";

    public int Zeit { get; set; } = 20;

    public int Punkte { get; set; } = 1;

    public string Erklaerung { get; set; } = "";

    public string Notizen { get; set; } = "";

    public double? Wert { get; set; }

    public double Toleranz { get; set; }

    public string Einheit { get; set; } = "";

    public List<EditorAntwort> Antworten { get; set; } = [];

    public bool IstWahrFalsch => Art == "choice" && Antworten.Count == 2 && Antworten[0].Text == "Wahr" && Antworten[1].Text == "Falsch";

    /// <summary>Anzeige-Typ: choice, tf, estimate oder order.</summary>
    public string Typ => IstWahrFalsch ? "tf" : Art;

    public static EditorFrage Neu(string typ = "choice")
    {
        static EditorAntwort A(string t = "", bool r = false) => new() { Text = t, Richtig = r };
        return typ switch
        {
            "tf" => new EditorFrage { Zeit = 15, Antworten = [A("Wahr"), A("Falsch")] },
            "estimate" => new EditorFrage { Art = "estimate", Zeit = 30 },
            "order" => new EditorFrage { Art = "order", Zeit = 30, Antworten = [A("", true), A("", true), A("", true)] },
            _ => new EditorFrage { Antworten = [A(), A(), A(), A()] },
        };
    }

    /// <summary>Fragetyp wechseln – vorhandene Texte bleiben, soweit sie passen.</summary>
    public void TypSetzen(string typ)
    {
        if (typ == "tf")
        {
            Art = "choice";
            Antworten = [new() { Text = "Wahr", Richtig = Antworten.ElementAtOrDefault(0)?.Richtig ?? true }, new() { Text = "Falsch", Richtig = Antworten.ElementAtOrDefault(1)?.Richtig ?? false }];
        }
        else if (typ == "estimate")
        {
            Art = "estimate";
            Antworten = [];
        }
        else
        {
            var behalten = Antworten.Where(a => !string.IsNullOrWhiteSpace(a.Text) && !(IstWahrFalsch && a.Text is "Wahr" or "Falsch")).ToList();
            Art = typ;
            while (behalten.Count < (behalten.Count >= 2 ? behalten.Count : typ == "order" ? 3 : 4))
            {
                behalten.Add(new EditorAntwort());
            }

            foreach (var a in behalten)
            {
                a.Richtig = typ == "order" || a.Richtig;
            }

            Antworten = behalten;
        }
    }

    /// <summary>Probleme der Frage (leer = in Ordnung).</summary>
    public List<string> Probleme()
    {
        var p = new List<string>();
        if (string.IsNullOrWhiteSpace(Text))
        {
            p.Add("Fragetext fehlt.");
        }

        switch (Art)
        {
            case "estimate":
                if (Wert is null || !double.IsFinite(Wert.Value))
                {
                    p.Add("Richtiger Wert fehlt.");
                }

                if (Toleranz < 0)
                {
                    p.Add("Toleranz darf nicht negativ sein.");
                }

                break;
            case "order":
                p.AddRange(Antworten.Select((a, i) => (a, i)).Where(x => string.IsNullOrWhiteSpace(x.a.Text)).Select(x => $"Element {x.i + 1} ist leer."));
                break;
            default:
                p.AddRange(Antworten.Select((a, i) => (a, i)).Where(x => string.IsNullOrWhiteSpace(x.a.Text)).Select(x => $"Antwort {"ABCDEF"[x.i]} ist leer."));
                if (!Antworten.Any(a => a.Richtig))
                {
                    p.Add("Keine Antwort als richtig markiert.");
                }

                break;
        }

        return p;
    }

    public EditorFrage Kopie()
    {
        var k = Von(ZuDto());
        return k;
    }

    public QuestionDto ZuDto() => new(Text, Zeit, Punkte, Antworten.Select(a => new OptionDto(a.Text, a.Richtig)).ToList(), Art, Erklaerung, Notizen,
        Art == "estimate" ? Wert : null, Art == "estimate" ? Toleranz : null, Art == "estimate" ? Einheit : null);

    public static EditorFrage Von(QuestionDto d) => new()
    {
        Text = d.Text,
        Art = Data.QuestionKinds.Norm(d.Kind),
        Zeit = d.TimeLimitSeconds,
        Punkte = d.PointsMultiplier,
        Erklaerung = d.Explanation ?? "",
        Notizen = d.Notes ?? "",
        Wert = d.CorrectValue,
        Toleranz = d.Tolerance ?? 0,
        Einheit = d.Unit ?? "",
        Antworten = (d.Options ?? []).Select(o => new EditorAntwort { Text = o.Text, Richtig = o.IsCorrect }).ToList(),
    };

    public static string Zahl(double? n) => n is null ? "" : n.Value.ToString("0.###", CultureInfo.GetCultureInfo("de-DE"));

    public static double? ZahlLesen(string? text) => double.TryParse((text ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;
}

/// <summary>Das Quiz im Editor; <see cref="ZuDto"/> liefert das Austauschformat (wie podium-*.json).</summary>
public sealed class EditorQuiz
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public int Id { get; set; }

    public string Titel { get; set; } = "";

    public string Beschreibung { get; set; } = "";

    public string Welt { get; set; } = "";

    public int? OrdnerId { get; set; }

    public List<EditorFrage> Fragen { get; set; } = [];

    public bool Gueltig => !string.IsNullOrWhiteSpace(Titel) && Fragen.Count > 0 && Fragen.All(f => f.Probleme().Count == 0);

    public QuizDto ZuDto() => new(Id, Titel, Beschreibung, Fragen.Select(f => f.ZuDto()).ToList()) { FolderId = OrdnerId, Theme = Welt };

    public string AlsJson() => JsonSerializer.Serialize(ZuDto(), Json);

    public static EditorQuiz Von(QuizDto d) => new()
    {
        Id = d.Id,
        Titel = d.Title,
        Beschreibung = d.Description ?? "",
        Welt = d.Theme ?? "",
        OrdnerId = d.FolderId,
        Fragen = d.Questions.Select(EditorFrage.Von).ToList(),
    };

    public static EditorQuiz? AusJson(string? json)
    {
        try
        {
            return json is null ? null : JsonSerializer.Deserialize<QuizDto>(json, Json) is { } d ? Von(d) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
