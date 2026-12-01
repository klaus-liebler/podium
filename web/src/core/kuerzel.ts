// Tastaturbefehle des Dozentenbereichs (webkern, Submodul extern/webkern): Jede Ansicht hat eine feste Nummer –
// Alt gedrückt halten, Nummer auf der oberen Ziffernreihe tippen, Alt loslassen; „?“ zeigt alle Kürzel.
// Die erlaubten Nummern liefert /api/webkern (PodiumBefehle.cs); webkern.js und webkern.css kommen als Static Web Asset.
// Nur im Dozentenbereich aktiv: Auf Leinwand, Handy, Fernbedienung und Anmeldeseiten fehlt #webkern-daten, dann greift kein Kürzel.

type Nummer = { nummer: number; titel: string; ziel: string | null; tooltip: string | null };

let geladen: Promise<void> | null = null;
let json = "";
let aktiv = false;
let tooltips = new Map<string, { titel: string; aria: string | null }>();

function assetsEinbinden() {
	if (document.querySelector("script[data-webkern]")) return;
	const css = document.createElement("link");
	css.rel = "stylesheet";
	css.href = "_content/Webkern.Oberflaeche/webkern.css";
	document.head.appendChild(css);
	const js = document.createElement("script");
	js.src = "_content/Webkern.Oberflaeche/webkern.js";
	js.dataset.webkern = "";
	document.head.appendChild(js);
}

async function laden() {
	try {
		const r = await fetch("api/webkern", { headers: { Accept: "application/json" }, credentials: "same-origin" });
		if (!r.ok) return;
		json = await r.text();
		const daten = JSON.parse(json) as { nummern: Nummer[] };
		tooltips = new Map(daten.nummern.filter(n => n.ziel).map(n => [n.ziel!, { titel: n.tooltip ?? `${n.titel} öffnen (Alt+${n.nummer})`, aria: n.nummer < 10 ? `Alt+${n.nummer}` : null }]));
		assetsEinbinden();
	} catch { /* ohne Netz: keine Kürzel */ }
}

/** Kürzel-Hinweise an die Links der Kopfzeile hängen (Tooltip und aria-keyshortcuts). */
function kopfzeileBeschriften() {
	for (const a of document.querySelectorAll<HTMLAnchorElement>("header.top a[href^='#/']")) {
		const t = tooltips.get(a.getAttribute("href")!);
		if (!t || a.dataset.webkernTitel) continue;
		a.dataset.webkernTitel = "1";
		a.title = a.title ? `${a.title} · ${t.titel}` : t.titel;
		if (t.aria) a.setAttribute("aria-keyshortcuts", t.aria);
	}
}

const beobachter = new MutationObserver(() => kopfzeileBeschriften());

/**
 * Bei jedem Ansichtswechsel aufrufen. Im Dozentenbereich: Nummern laden (einmal je Seitenaufruf; nach An- und Abmelden neu)
 * und #webkern-daten setzen; sonst #webkern-daten entfernen.
 */
export async function kuerzelFuerAnsicht(dozentenbereich: boolean, neuLaden = false) {
	aktiv = dozentenbereich;
	if (!dozentenbereich) {
		document.getElementById("webkern-daten")?.remove();
		beobachter.disconnect();
		return;
	}
	if (neuLaden || !geladen) geladen = laden();
	await geladen;
	// inzwischen weiter zu Leinwand, Handy oder Anmeldung? Dann nichts setzen
	if (!json || !aktiv) return;
	let el = document.getElementById("webkern-daten");
	if (!el) {
		el = document.createElement("span");
		el.id = "webkern-daten";
		el.hidden = true;
		document.body.appendChild(el);
	}
	el.setAttribute("data-webkern", json);
	beobachter.observe(document.body, { childList: true, subtree: true });
	kopfzeileBeschriften();
}
