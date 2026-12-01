// Anmeldung, Einladung/Passwort-Link einlösen, eigenes Konto, Benutzerverwaltung (Admin). Klassisch und schlicht.
import { html, nothing } from "lit";
import { customElement, property, state } from "lit/decorators.js";
import { LightElement } from "../core/util.ts";
import { ApiError, api, getMe, methods, setMe, type LoginResult, type Me, type Methods } from "../core/session.ts";
import { mitPasskeyAnmelden, passkeyMoeglich } from "../core/passkey.ts";

const fmt = (d: string | null) => d ? new Date(d).toLocaleString("de-DE", { dateStyle: "medium", timeStyle: "short" }) : "–";
const val = (root: HTMLElement, id: string) => (root.querySelector<HTMLInputElement>("#" + id)?.value ?? "");


// ---------------------------------------------------------------- Anmeldung
/** Nach erster Stufe: angemeldet → Ziel, sonst zweiter Faktor auf der Anmeldeseite */
export function nachAnmeldung(r: LoginResult, next = "#/"): "code" | "setup" | null {
	if (typeof r.twoFactor === "string") return r.twoFactor;
	setMe(r as Me);
	location.hash = next || "#/";
	return null;
}

/** QR-Code, Schlüssel zum Abtippen und Code-Feld zum Einrichten der Authenticator-App (Anmeldung und „Mein Konto“) */
function totpEinrichtung(s: { key: string; qr: string } | null, absenden: (e: Event) => void, busy: boolean) {
	return html`<form class="totp-setup" @submit=${absenden}>
		<p>Scannen Sie den QR-Code mit einer Authenticator-App (z. B. Microsoft Authenticator, FreeOTP, Aegis, 2FAS) und geben Sie den
			angezeigten sechsstelligen Code ein.</p>
		${s ? html`<div class="totp-row"><img class="totp-qr" src=${s.qr} alt="QR-Code für die Authenticator-App" width="180" height="180">
			<p class="small">Oder den Schlüssel von Hand eingeben:<br><code class="totp-key">${s.key}</code><br><span class="muted">zeitbasiert (TOTP), 6 Stellen</span></p></div>`
			: html`<p class="muted">QR-Code wird erzeugt …</p>`}
		<label class="field"><span>Code aus der App</span><input type="text" id="totp-code" inputmode="numeric" autocomplete="one-time-code" maxlength="8" required></label>
		<button class="primary" type="submit" ?disabled=${busy}>Einrichten</button>
	</form>`;
}

function codesAnzeigen(codes: string[]) {
	return html`<div class="msg ok">Der zweite Faktor ist eingerichtet.</div>
		<p>Bewahren Sie diese <b>Wiederherstellungscodes</b> sicher auf (ausdrucken oder im Passwortsafe). Jeder gilt einmal, falls das Telefon
			verloren geht. Sie werden nur jetzt angezeigt.</p>
		<ul class="totp-codes">${codes.map(c => html`<li><code>${c}</code></li>`)}</ul>`;
}

@customElement("login-view")
export class LoginView extends LightElement {
	@property() next = "#/";
	@state() private error = "";
	@state() private busy = false;
	/** Ersteinrichtung: Datenbank enthält noch kein Konto -> erstes Admin-Konto anlegen */
	@state() private setup = false;
	/** Fehlermeldung nach Rückkehr vom Hochschul-Login (#/login?ssoerror=…) */
	@property() ssoError = "";
	/** Rückkehr vom Identitätsdienst mit offenem zweiten Faktor (#/login?zweiterfaktor=1) */
	@property({ type: Boolean }) zweiterFaktor = false;
	@state() private m: Methods | null = null;
	/** zweite Stufe: Code eingeben oder (Admins ohne Faktor) erst einrichten */
	@state() private faktor: "code" | "setup" | null = null;
	@state() private einrichtung: { key: string; qr: string } | null = null;
	@state() private codes: string[] | null = null;
	@state() private wiederherstellung = false;

	override connectedCallback() {
		super.connectedCallback();
		document.body.className = "teacher"; document.title = "Podium – Anmeldung";
		if (this.ssoError) this.error = this.ssoError;
		void methods().then(m => { this.m = m; });
		if (this.zweiterFaktor) void api<{ twoFactor: "code" | "setup" }>("auth/2fa").then(r => this.zweiteStufe(r.twoFactor)).catch(e => { this.error = (e as Error).message; });
		else void getMe(true).then(m => { if (m) location.hash = this.next; });
		void api<{ needed: boolean }>("auth/setup").then(s => {
			this.setup = s.needed;
			if (s.needed) document.title = "Podium – Ersteinrichtung";
		}).catch(() => { });
	}
	override firstUpdated() { this.querySelector<HTMLInputElement>("#user")?.focus(); }
	override updated(changed: Map<string, unknown>) {
		if (changed.has("setup")) this.querySelector<HTMLInputElement>("#user")?.focus();
		if (changed.has("faktor") && this.faktor) this.querySelector<HTMLInputElement>("#totp-code")?.focus();
	}

	private zweiteStufe(f: "code" | "setup" | null) {
		this.faktor = f;
		this.setup = false;
		if (f === "setup") void api<{ key: string; qr: string }>("auth/2fa/setup").then(s => { this.einrichtung = s; }).catch(e => { this.error = (e as Error).message; });
	}

	private async submit(e: Event) {
		e.preventDefault();
		if (this.setup && val(this, "pw") !== val(this, "pw2")) { this.error = "Die beiden Passwörter stimmen nicht überein."; return; }
		this.busy = true; this.error = "";
		try {
			const r = this.setup
				? await api<LoginResult>("auth/setup", { method: "POST", json: { userName: val(this, "user"), displayName: val(this, "name"), password: val(this, "pw") } })
				: await api<LoginResult>("auth/login", { method: "POST", json: { userName: val(this, "user"), password: val(this, "pw") } });
			this.zweiteStufe(nachAnmeldung(r, this.next));
		} catch (err) {
			this.error = (err as Error).message;
			if ((err as ApiError).status === 409) this.setup = false;   // jemand anderes war schneller
		}
		finally { this.busy = false; }
	}

	private async passkey() {
		this.busy = true; this.error = "";
		try { this.zweiteStufe(nachAnmeldung(await mitPasskeyAnmelden<LoginResult>(), this.next)); }
		catch (err) { this.error = (err as Error).message; }
		finally { this.busy = false; }
	}

	private async code(e: Event) {
		e.preventDefault();
		this.busy = true; this.error = "";
		try {
			const json = this.wiederherstellung ? { recoveryCode: val(this, "totp-code") } : { code: val(this, "totp-code") };
			setMe(await api<Me>("auth/2fa", { method: "POST", json }));
			location.hash = this.next || "#/";
		} catch (err) { this.error = (err as Error).message; }
		finally { this.busy = false; }
	}

	private async einrichten(e: Event) {
		e.preventDefault();
		this.busy = true; this.error = "";
		try {
			const r = await api<{ recoveryCodes: string[]; me: Me }>("auth/2fa/enable", { method: "POST", json: { code: val(this, "totp-code") } });
			setMe(r.me);
			this.codes = r.recoveryCodes;
		} catch (err) { this.error = (err as Error).message; }
		finally { this.busy = false; }
	}

	protected override render() {
		const fehler = this.error ? html`<div class="msg err" role="alert">${this.error}</div>` : nothing;
		if (this.codes) return html`<div class="auth-page"><div class="box auth-box">
			<h1>Podium</h1>${codesAnzeigen(this.codes)}
			<button class="primary" @click=${() => { location.hash = this.next || "#/"; }}>Weiter zu Podium</button>
		</div></div>`;
		if (this.faktor === "setup") return html`<div class="auth-page"><div class="box auth-box">
			<h1>Zweiten Faktor einrichten</h1>
			<p class="muted small">Für Administrator·innen ist ein zweiter Faktor Pflicht.</p>
			${fehler}${totpEinrichtung(this.einrichtung, e => this.einrichten(e), this.busy)}
		</div></div>`;
		if (this.faktor === "code") return html`<div class="auth-page"><form class="box auth-box" @submit=${(e: Event) => this.code(e)}>
			<h1>Zweiter Faktor</h1>
			${fehler}
			<p>${this.wiederherstellung ? "Geben Sie einen Ihrer Wiederherstellungscodes ein." : "Geben Sie den sechsstelligen Code aus Ihrer Authenticator-App ein."}</p>
			<label class="field"><span>${this.wiederherstellung ? "Wiederherstellungscode" : "Code"}</span>
				<input type="text" id="totp-code" autocomplete=${this.wiederherstellung ? "off" : "one-time-code"} inputmode=${this.wiederherstellung ? "text" : "numeric"} required></label>
			<button class="primary" type="submit" ?disabled=${this.busy}>Anmelden</button>
			<p class="small"><a href="#" @click=${(e: Event) => { e.preventDefault(); this.wiederherstellung = !this.wiederherstellung; }}>
				${this.wiederherstellung ? "Code aus der App eingeben" : "Telefon verloren? Mit Wiederherstellungscode anmelden"}</a></p>
		</form></div>`;
		if (this.setup) return html`<div class="auth-page">
			<form class="box auth-box" @submit=${(e: Event) => this.submit(e)}>
				<h1>Podium</h1>
				<p><b>Ersteinrichtung</b> – es gibt noch kein Konto. Legen Sie jetzt das Administrator-Konto an.
					Das geht nur dieses eine Mal; weitere Konten entstehen danach per Einladungslink. Danach richten Sie den zweiten Faktor ein.</p>
				${fehler}
				<label class="field"><span>Benutzername (a–z, 0–9, . _ -)</span><input type="text" id="user" autocomplete="username" required pattern="[a-zA-Z0-9._\\-]{2,40}"></label>
				<label class="field"><span>Anzeigename</span><input type="text" id="name" autocomplete="name" placeholder="z. B. Prof. Erika Muster"></label>
				<label class="field"><span>Passwort (mindestens 10 Zeichen)</span><input type="password" id="pw" autocomplete="new-password" minlength="10" required></label>
				<label class="field"><span>Passwort wiederholen</span><input type="password" id="pw2" autocomplete="new-password" minlength="10" required></label>
				<button class="primary" type="submit" ?disabled=${this.busy}>Admin-Konto anlegen</button>
			</form>
		</div>`;
		const m = this.m;
		const sso = !!(m?.saml || m?.oidc);
		const kacheln = [
			m?.saml ? html`<div class="box auth-box">
				<h2>${m.saml.name}</h2>
				<p class="muted small">Für Mitarbeitende der Hochschule: Anmeldung mit der zentralen Hochschulkennung – ohne eigenes Podium-Passwort.</p>
				<a class="button primary auth-sso" href="api/auth/saml/login">Mit Hochschulkennung anmelden</a>
			</div>` : null,
			m?.oidc ? html`<div class="box auth-box">
				<h2>${m.oidc.name}</h2>
				<p class="muted small">Single Sign-on über den Identitätsdienst Ihrer Einrichtung (OpenID Connect).</p>
				<a class="button primary auth-sso" href="api/auth/oidc/login">Mit ${m.oidc.name} anmelden</a>
			</div>` : null,
			m?.passkey ? html`<div class="box auth-box">
				<h2>Passkey</h2>
				<p class="muted small">Ohne Passwort: Fingerabdruck, Gesicht oder Geräte-PIN. Einen Passkey legen Sie nach der ersten Anmeldung unter „Mein Konto“ an.</p>
				<button class="primary auth-sso" type="button" ?disabled=${this.busy || !passkeyMoeglich()} @click=${() => this.passkey()}>Mit Passkey anmelden</button>
				${passkeyMoeglich() ? nothing : html`<p class="muted small">Dieser Browser unterstützt keine Passkeys.</p>`}
			</div>` : null,
			!m || m.password ? html`<form class="box auth-box" @submit=${(e: Event) => this.submit(e)}>
				<h2>${sso ? "Lokales Podium-Konto" : "Benutzername und Passwort"}</h2>
				${sso ? html`<p class="muted small">Für Konten mit eigenem Benutzernamen und Passwort (z. B. per Einladungslink angelegt).</p>` : nothing}
				<label class="field"><span>Benutzername</span><input type="text" id="user" autocomplete="username" required></label>
				<label class="field"><span>Passwort</span><input type="password" id="pw" autocomplete="current-password" required></label>
				<button class=${sso ? "" : "primary"} type="submit" ?disabled=${this.busy}>${sso ? "Mit lokalem Nutzer anmelden" : "Anmelden"}</button>
				<p class="muted small">Passwort vergessen? Bitte bei der Administration einen Link zum Zurücksetzen anfordern.</p>
			</form>` : null,
		].filter(k => k !== null);
		return html`<div class="auth-page">
			<div class="auth-wrap">
				<h1>Podium</h1>
				<p class="muted">Dozentenbereich – bitte anmelden. Studierende brauchen keine Anmeldung – sie treten per QR-Code bei.</p>
				${fehler}
				<div class="auth-split" style=${`--kacheln:${Math.max(1, kacheln.length)}`}>${kacheln}</div>
			</div>
		</div>`;
	}
}

// ---------------------------------------------------------------- Einladung / Passwort-Link einlösen
interface InviteInfo { kind: "invite" | "reset"; note: string; expiresUtc: string; userName: string | null; displayName: string | null; }

@customElement("invite-view")
export class InviteView extends LightElement {
	@property() token = "";
	@state() private info: InviteInfo | null = null;
	@state() private error = "";
	@state() private busy = false;

	override connectedCallback() {
		super.connectedCallback();
		document.body.className = "teacher"; document.title = "Podium – Zugang einrichten";
		api<InviteInfo>(`invite/${encodeURIComponent(this.token)}`).then(i => { this.info = i; }).catch(e => { this.error = (e as Error).message; });
	}

	private async submit(e: Event) {
		e.preventDefault();
		if (val(this, "pw") !== val(this, "pw2")) { this.error = "Die beiden Passwörter stimmen nicht überein."; return; }
		this.busy = true; this.error = "";
		try {
			const r = await api<LoginResult>(`invite/${encodeURIComponent(this.token)}`, { method: "POST", json: { userName: val(this, "user"), displayName: val(this, "name"), password: val(this, "pw") } });
			if (nachAnmeldung(r)) location.hash = "#/login?zweiterfaktor=1";   // Admin: zweiter Faktor ist Pflicht
		} catch (err) { this.error = (err as Error).message; }
		finally { this.busy = false; }
	}

	protected override render() {
		const i = this.info;
		return html`<div class="auth-page">
			<form class="box auth-box" @submit=${(e: Event) => this.submit(e)}>
				<h1>Podium</h1>
				${!i && !this.error ? html`<p>Link wird geprüft …</p>` : nothing}
				${this.error ? html`<div class="msg err" role="alert">${this.error}</div>` : nothing}
				${i?.kind === "invite" ? html`
					<p>Sie wurden eingeladen, Podium als Dozent·in zu nutzen. Legen Sie Ihren Zugang an:</p>
					<label class="field"><span>Benutzername (a–z, 0–9, . _ -)</span><input type="text" id="user" autocomplete="username" required pattern="[a-zA-Z0-9._\\-]{2,40}"></label>
					<label class="field"><span>Anzeigename</span><input type="text" id="name" autocomplete="name" placeholder="z. B. Prof. Erika Muster"></label>` : nothing}
				${i?.kind === "reset" ? html`<p>Neues Passwort für <b>${i.displayName}</b> (${i.userName}) festlegen:</p>` : nothing}
				${i ? html`
					<label class="field"><span>Passwort (mindestens 10 Zeichen)</span><input type="password" id="pw" autocomplete="new-password" minlength="10" required></label>
					<label class="field"><span>Passwort wiederholen</span><input type="password" id="pw2" autocomplete="new-password" minlength="10" required></label>
					<button class="primary" type="submit" ?disabled=${this.busy}>${i.kind === "invite" ? "Zugang anlegen" : "Passwort speichern"}</button>
					<p class="muted small">Der Link gilt bis ${fmt(i.expiresUtc)} und nur einmal.</p>` : nothing}
				${this.error && !i ? html`<p><a href="#/login">Zur Anmeldung</a></p>` : nothing}
			</form>
		</div>`;
	}
}

