using System.Security.Claims;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

using Podium.Auth;

using CorePerfect.Oberflaeche;
using CorePerfect.Oberflaeche.Befehle;
using CorePerfect.Oberflaeche.Suche;

namespace Podium.Tests;

/// <summary>Tastaturbefehle des Dozentenbereichs (coreperfect): feste Nummern, jede Route der Oberfläche erfasst, Benutzer nur für Admins.</summary>
public sealed partial class BefehleTests
{
    private static readonly Befehlsregister Register = Befehlsregister.Erstellen(PodiumBefehle.Registrieren);

    [GeneratedRegex(@"case ""([a-z]+)"":")]
    private static partial Regex Routenfall();

    private static string Wurzel()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Podium.csproj")))
            {
                return d.FullName;
            }
        }

        throw new InvalidOperationException("Podium.csproj nicht gefunden.");
    }

    /// <summary>Erster Teil der Hash-Route eines Befehls: „#/edit/new“ → „edit“, „#/“ → „“.</summary>
    private static string Teil(string ziel) => ziel.TrimStart('#', '/').Split('/', '?')[0];

    [Fact]
    public void Jede_Route_der_Oberflaeche_hat_eine_Nummer_oder_ist_ausgenommen()
    {
        var main = File.ReadAllText(Path.Combine(Wurzel(), "web", "src", "main.ts"));
        var routen = Routenfall().Matches(main).Select(m => m.Groups[1].Value).Append("").ToHashSet();
        var abgedeckt = Register.Befehle.Where(b => b.Nummer is not null && b.Ziel!.StartsWith('#')).Select(b => Teil(b.Ziel!))
            .Concat(Register.Ausnahmen.Select(a => a.Route)).ToHashSet();

        routen.Where(r => !abgedeckt.Contains(r)).ShouldBeEmpty();
        Register.Ausnahmen.Select(a => a.Route).Where(r => !routen.Contains(r) && !r.StartsWith("dozent", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void Jede_Blazor_Seite_hat_eine_Nummer_oder_ist_ausgenommen()
    {
        Routenabdeckung.Fehlende(Register, typeof(Podium.Oberflaeche.App).Assembly).ShouldBeEmpty();
        Routenabdeckung.OhneNummer(Register, typeof(Podium.Oberflaeche.App).Assembly).ShouldBeEmpty();
    }

    [Fact]
    public void Feste_Nummern_und_Alles_Suche()
    {
        Register.Befehle.Where(b => b.Nummer is not null).OrderBy(b => b.Nummer).Select(b => $"{b.Nummer} {b.Titel}")
            .ShouldBe(["1 Meine Quizze", "2 Neues Quiz", "3 Musik", "4 Papierkorb", "5 Mein Konto", "6 Benutzer", "7 Hilfe und Tastenkürzel"]);
        Register.Suchfeld!.Selektor.ShouldBe("#pd-allessuche");
        Register.Tooltip("dozent/musik").ShouldBe("Musik öffnen (Alt+3)");
    }

    [Fact]
    public async Task Benutzer_nur_fuer_Admins()
    {
        var dienste = new ServiceCollection().AddLogging();
        dienste.AddAuthorizationBuilder().AddPolicy(AuthApi.AdminPolicy, p => p.RequireClaim(PodiumIdentity.AdminClaim, "true"));
        var suche = dienste.AddBefehle(PodiumBefehle.Registrieren).BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<BefehlsSuche>();
        ClaimsPrincipal Person(bool admin) => new(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "lehrkraft"), .. admin ? [new Claim(PodiumIdentity.AdminClaim, "true")] : Array.Empty<Claim>()], "Test"));

        (await suche.ErlaubteAsync(Person(false), TestContext.Current.CancellationToken)).Where(b => b.Nummer is not null).Select(b => b.Nummer).ShouldBe([1, 2, 4, 3, 5, 7]);
        (await suche.ErlaubteAsync(Person(true), TestContext.Current.CancellationToken)).Where(b => b.Nummer is not null).Select(b => b.Nummer).ShouldBe([1, 2, 4, 3, 5, 6, 7]);
        (await suche.ErlaubteAsync(new ClaimsPrincipal(new ClaimsIdentity()), TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }
}
