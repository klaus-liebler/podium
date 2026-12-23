using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Podium.Tests;

/// <summary>
/// Die SAML-Metadaten des Service Providers (/Saml2) dürfen sich nach außen nicht ändern: Entity-ID, ACS (/Saml2/Acs, nur HTTP-POST),
/// Verschlüsselungsverfahren, angeforderte Attribute, Organisation und Kontakt. Verglichen wird mit <c>saml-metadaten.xml</c> (Stand vor
/// dem Umstieg auf coreperfect, 01.12.2026). Je Abruf wechseln nur die Kennung (ID) und damit die Signatur; das Zertifikat erzeugt der Test
/// selbst – diese drei Teile werden vor dem Vergleich herausgenommen.
/// </summary>
public sealed partial class SamlMetadatenTests
{
    [GeneratedRegex(@" ID=""_[0-9a-f]+""")]
    private static partial Regex Kennung();

    [GeneratedRegex(@"<Signature xmlns=""http://www.w3.org/2000/09/xmldsig#"">.*?</Signature>", RegexOptions.Singleline)]
    private static partial Regex Signatur();

    [GeneratedRegex(@"<X509Certificate>[^<]*</X509Certificate>")]
    private static partial Regex Zertifikat();

    public static string Normalisieren(string xml)
        => Zertifikat().Replace(Signatur().Replace(Kennung().Replace(xml, ""), ""), "<X509Certificate>…</X509Certificate>");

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

    private static int FreierPort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    [Fact]
    public async Task Metadaten_unter_Saml2_bleiben_unveraendert()
    {
        var abbruch = TestContext.Current.CancellationToken;
        var ordner = Directory.CreateTempSubdirectory("podium-saml-").FullName;
        var port = FreierPort();
        var start = new ProcessStartInfo("dotnet", $"\"{Path.Combine(AppContext.BaseDirectory, "Podium.dll")}\" --urls http://127.0.0.1:{port}")
        {
            WorkingDirectory = Wurzel(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["DbPath"] = Path.Combine(ordner, "podium.db");
        start.Environment["KeysPath"] = Path.Combine(ordner, "schluessel");
        start.Environment["PublicBaseUrl"] = "https://podium.example.org";
        start.Environment["Saml__IdpEntityId"] = "https://idp.example.org/idp/shibboleth";
        start.Environment["Saml__CertPath"] = Path.Combine(ordner, "saml-sp.pfx");
        start.Environment["Saml__ContactEmail"] = "it@example.org";
        using var app = Process.Start(start)!;
        app.OutputDataReceived += (_, _) => { };
        app.ErrorDataReceived += (_, _) => { };
        app.BeginOutputReadLine();
        app.BeginErrorReadLine();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            string? xml = null;
            for (var i = 0; i < 120 && xml is null; i++)
            {
                try
                {
                    var antwort = await http.GetAsync("Saml2", abbruch);
                    if (antwort.IsSuccessStatusCode)
                    {
                        xml = await antwort.Content.ReadAsStringAsync(abbruch);
                    }
                }
                catch (HttpRequestException)
                {
                    // startet noch
                }

                app.HasExited.ShouldBeFalse("Podium hat sich beim Start beendet.");
                if (xml is null)
                {
                    await Task.Delay(500, abbruch);
                }
            }

            xml.ShouldNotBeNull("/Saml2 hat nicht geantwortet.");
            var erwartet = await File.ReadAllTextAsync(Path.Combine(Wurzel(), "tests", "Podium.Tests", "saml-metadaten.xml"), abbruch);
            Normalisieren(xml).ShouldBe(erwartet);
        }
        finally
        {
            app.Kill(entireProcessTree: true);
            await app.WaitForExitAsync(CancellationToken.None);
            try
            {
                Directory.Delete(ordner, recursive: true);
            }
            catch (IOException)
            {
                // SQLite gibt die Datei manchmal verzögert frei; Temp-Ordner räumt das System auf
            }
        }
    }
}
