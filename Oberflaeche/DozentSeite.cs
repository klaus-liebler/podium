using System.Security.Claims;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

using Podium.Auth;

namespace Podium.Oberflaeche;

/// <summary>Basis der Seiten im Dozentenbereich: angemeldete Person, Datenzugriff, Meldungen.</summary>
public abstract class DozentSeite : ComponentBase
{
    [CascadingParameter]
    private Task<AuthenticationState>? Anmeldung { get; set; }

    [Inject]
    protected Datenzugriff Daten { get; set; } = default!;

    [Inject]
    protected NavigationManager Navigation { get; set; } = default!;

    /// <summary>Meldung oben auf der Seite (Fehler oder Erfolg); <c>null</c> = keine.</summary>
    protected (string Text, bool Ok)? Meldung { get; set; }

    protected async Task<ClaimsPrincipal> NutzerAsync() => Anmeldung is null ? new ClaimsPrincipal() : (await Anmeldung).User;

    protected async Task<int> KontoAsync() => (await NutzerAsync()).UserId();

    protected async Task<bool> IstAdminAsync() => (await NutzerAsync()).HasClaim(PodiumIdentity.AdminClaim, "true");

    protected void Fehler(string text) => Meldung = (text, false);

    protected void Erfolg(string text) => Meldung = (text, true);
}
