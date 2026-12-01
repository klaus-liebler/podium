// Einstieg: eine einzige Seite mit Hash-Routing.
//   #/                 Dozentenbereich (Quiz-Übersicht)
//   #/folder/<id>      Dozentenbereich, ein Ordner (z. B. Kurs) geöffnet
//   #/edit/new|<id>    Quiz-Editor (#/edit/new?folder=<id> legt im Ordner an)
//   #/host/<pin>/<key> Leinwand (3D-Welt, Musik)
//   #/join[/<pin>]     Handy der Studierenden (Ziel des QR-Codes bei Quiz)
//   #/login · #/invite/<token> · #/account · #/users   Anmeldung und Konten
//   #/zu/dozent/…      nach der Anmeldung zurück in den Dozentenbereich (Blazor, /dozent…)
//   #/ask/<pin>        anonyme Antwortseite einer Live-Fragerunde (ohne Login/Avatar)
//   #/music            Musikmanager (Musik je Spielabschnitt, eigene Uploads) · #/music/quiz/<id> eigene Musik eines Quiz
//   #/preview/<welt>   Szenen-Vorschau (Admin): Leinwand mit 20 Beispielteilnehmenden, ohne echtes Spiel
//   #/remote/<pin>     Fernbedienung (Handy der Lehrperson, mit Anmeldung)
//   #/session/<id>     Auswertung einer gespielten Runde · #/shared/<token> geteiltes Quiz · #/trash Papierkorb
// Tastaturbefehle (webkern, core/kuerzel.ts): im Dozentenbereich Alt+Nummer für jede Ansicht und „?“ für die Übersicht.
import "./styles/game.css";
import "./styles/player.css";
import "./styles/teacher.css";
import "./styles/direct.css";
import { html, type TemplateResult } from "lit";
import { customElement, state } from "lit/decorators.js";
import { LightElement, nav } from "./core/util.ts";
import { kuerzelFuerAnsicht } from "./core/kuerzel.ts";
import "./views/host-view.ts";
import "./views/player-view.ts";
import "./views/auth-views.ts";
import "./views/remote-view.ts";

@customElement("podium-app")
export class PodiumApp extends LightElement {
	@state() private route = location.hash;
	private warDozentenbereich = false;

	/** Ansichten des Dozentenbereichs (mit Tastaturbefehlen); Leinwand, Handy, Fernbedienung und Anmeldung gehören nicht dazu. */
	static readonly Dozentenbereich = new Set(["", "folder", "edit", "music", "trash", "account", "users", "session"]);

	protected override updated() {
		const teil = this.route.replace(/^#\/?/, "").split("?")[0].split("/")[0];
		const dozent = PodiumApp.Dozentenbereich.has(teil);
		void kuerzelFuerAnsicht(dozent, dozent && !this.warDozentenbereich);
		this.warDozentenbereich = dozent;
	}

	override connectedCallback() {
		super.connectedCallback();
		window.addEventListener("hashchange", () => {
			// ungespeicherte Änderungen (z. B. im Editor)? Bei „Abbrechen“ zurück zur bisherigen Adresse, ohne neu zu rendern
			if (location.hash !== this.route && nav.guard && !nav.guard()) { history.replaceState(null, "", this.route || "#/"); return; }
			this.route = location.hash;
		});
	}

	/** Zur Blazor-Seite des Dozentenbereichs (relativ, damit es auch unter einem Unterpfad funktioniert) */
	private weiter(pfad: string): TemplateResult { location.replace(pfad); return html``; }

	protected override render(): TemplateResult {
		const [path, query = ""] = this.route.replace(/^#\/?/, "").split("?");
		const parts = path.split("/").filter(Boolean);
		switch (parts[0]) {
			// Rücksprung nach der Anmeldung auf eine Seite des Dozentenbereichs (Blazor): nur relative Pfade unter /dozent
			// Ansichten, die schon im Blazor-Dozentenbereich sind (/dozent…): alte Lesezeichen und Links weiterleiten
			case "trash": return this.weiter("dozent/papierkorb");
			case "users": return this.weiter("dozent/benutzer");
			case "music": return this.weiter(parts[1] === "quiz" ? `dozent/musik/quiz/${Number(parts[2] ?? 0)}` : "dozent/musik");
			case "session": return this.weiter(`dozent/auswertung/${Number(parts[1] ?? 0)}`);
			case "shared": return this.weiter(`dozent/geteilt/${encodeURIComponent(parts[1] ?? "")}`);
			case "zu": { const ziel = path.slice(2); if (/^\/dozent(\/[\w\-\/]*)?$/.test(ziel)) location.replace("." + ziel + (query ? "?" + query : "")); else location.hash = "#/"; return html``; }
			case "login": { const q = new URLSearchParams(query); return html`<login-view .next=${q.get("next") ?? "#/"} .ssoError=${q.get("ssoerror") ?? ""} .zweiterFaktor=${q.has("zweiterfaktor")}></login-view>`; }
			case "invite": return html`<invite-view .token=${parts[1] ?? ""}></invite-view>`;
			case "account": return html`<account-view></account-view>`;
			case "host": return html`<host-view .pin=${parts[1] ?? ""} .hostKey=${parts[2] ?? ""}></host-view>`;
			case "preview": return html`<host-view .preview=${parts[1] ?? "studio"}></host-view>`;
			case "remote": return html`<remote-view .pin=${parts[1] ?? ""}></remote-view>`;
			case "join": return html`<player-view .pin=${parts[1] ?? ""}></player-view>`;
			case "ask": return html`<player-view .pin=${parts[1] ?? ""} .anon=${true}></player-view>`;
			case "edit": {
				const q = new URLSearchParams(query), ordner = Number(q.get("folder") ?? 0), frage = Number(q.get("frage") ?? 0);
				return this.weiter(parts[1] === "new" ? `dozent/quiz/neu${ordner ? `?ordner=${ordner}` : ""}` : `dozent/quiz/${Number(parts[1] ?? 0)}${frage ? `?frage=${frage}` : ""}`);
			}
			case "folder": return this.weiter(`dozent/ordner/${Number(parts[1] ?? 0)}`);
			default: return this.weiter("dozent");
		}
	}
}
