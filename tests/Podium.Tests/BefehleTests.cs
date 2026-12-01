using System.Security.Claims;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

using Podium.Auth;

using Webkern.Oberflaeche;
using Webkern.Oberflaeche.Befehle;
using Webkern.Oberflaeche.Suche;

namespace Podium.Tests;

/// <summary>Tastaturbefehle des Dozentenbereichs (webkern): feste Nummern, jede Route der Oberfläche erfasst, Benutzer nur für Admins.</summary>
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
        var abgedeckt = Register.Befehle.Where(b => b.Nummer is not null).Select(b => Teil(b.Ziel!))
            .Concat(Register.Ausnahmen.Select(a => a.Route)).ToHashSet();

        routen.Where(r => !abgedeckt.Contains(r)).ShouldBeEmpty();
        Register.Ausnahmen.Select(a => a.Route).Where(r => !routen.Contains(r)).ShouldBeEmpty();
    }

    [Fact]
    public void Feste_Nummern_und_keine_Befehlssuche()
    {
        Register.Befehle.Select(b => $"{b.Nummer} {b.Ziel}").ShouldBe(["1 #/", "2 #/edit/new", "3 #/music", "4 #/trash", "5 #/account", "6 #/users"]);
        Register.Suchfeld.ShouldBeNull();
        Register.Tooltip("#/music").ShouldBe("Musik öffnen (Alt+3)");
    }

    [Fact]
    public async Task Benutzer_nur_fuer_Admins()
    {
        var dienste = new ServiceCollection().AddLogging();
        dienste.AddAuthorizationBuilder().AddPolicy(AuthApi.AdminPolicy, p => p.RequireClaim(PodiumIdentity.AdminClaim, "true"));
        var suche = dienste.AddBefehle(PodiumBefehle.Registrieren).BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<BefehlsSuche>();
        ClaimsPrincipal Person(bool admin) => new(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "lehrkraft"), .. admin ? [new Claim(PodiumIdentity.AdminClaim, "true")] : Array.Empty<Claim>()], "Test"));

        (await suche.ErlaubteAsync(Person(false), TestContext.Current.CancellationToken)).Select(b => b.Nummer).ShouldBe([1, 2, 3, 4, 5]);
        (await suche.ErlaubteAsync(Person(true), TestContext.Current.CancellationToken)).Select(b => b.Nummer).ShouldBe([1, 2, 3, 4, 5, 6]);
        (await suche.ErlaubteAsync(new ClaimsPrincipal(new ClaimsIdentity()), TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }
}
