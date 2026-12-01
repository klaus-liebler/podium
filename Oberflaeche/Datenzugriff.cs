using Podium.Data;

namespace Podium.Oberflaeche;

/// <summary>
/// Datenbankzugriff der Blazor-Seiten: je Aktion ein eigener Bereich (frischer DbContext), weil eine Blazor-Verbindung lange lebt und
/// Aufrufe sich überschneiden können. Rechte prüft jede Seite selbst über die Konto-Id (nur eigene Daten, wie die API).
/// </summary>
public sealed class Datenzugriff(IServiceScopeFactory bereiche)
{
    public async Task<T> MitAsync<T>(Func<AppDb, Task<T>> aktion)
    {
        ArgumentNullException.ThrowIfNull(aktion);
        await using var bereich = bereiche.CreateAsyncScope();
        return await aktion(bereich.ServiceProvider.GetRequiredService<AppDb>());
    }

    public async Task MitAsync(Func<AppDb, Task> aktion)
    {
        ArgumentNullException.ThrowIfNull(aktion);
        await using var bereich = bereiche.CreateAsyncScope();
        await aktion(bereich.ServiceProvider.GetRequiredService<AppDb>());
    }

    /// <summary>Mit allen Diensten des Bereichs (z. B. UserManager).</summary>
    public async Task<T> DiensteAsync<T>(Func<IServiceProvider, Task<T>> aktion)
    {
        ArgumentNullException.ThrowIfNull(aktion);
        await using var bereich = bereiche.CreateAsyncScope();
        return await aktion(bereich.ServiceProvider);
    }
}
