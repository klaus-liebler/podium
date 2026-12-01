// Helfer für den Dozentenbereich (Blazor) als eigenes Skript wwwroot/dozent.js (vite.dozent.config.ts), aus denselben Quellen wie
// Leinwand und Handy: Markdown-Darstellung (core/markdown.ts, Formeln als MathML), Markdown-Eingabe mit Formatierungsleiste,
// Vorschau und Bild-Upload (views/md-input.ts), Probehören, Strg+S und Warnung vor dem Verlassen.
import { mdPlain, mdToHtml } from "./core/markdown.ts";
import "./views/md-input.ts";
import type { MdInput } from "./views/md-input.ts";

declare global { interface Window { podiumMarkdown: unknown } }

window.podiumMarkdown = {
	/** HTML für ein Element setzen (Blazor ruft das nach dem Rendern auf) */
	einsetzen(el: HTMLElement | null, text: string, nurText: boolean) {
		if (!el) return;
		if (nurText) el.textContent = mdPlain(text ?? "");
		else el.innerHTML = mdToHtml(text ?? "");
	},
};

// Kleine Helfer des Dozentenbereichs (Blazor): Probehören im Musikmanager
let audio: HTMLAudioElement | null = null;
interface DotNetRef { invokeMethodAsync(name: string, ...args: unknown[]): Promise<unknown> }
let ungespeichert = false;
window.addEventListener("beforeunload", (e) => { if (ungespeichert) e.preventDefault(); });
let strgS: ((e: KeyboardEvent) => void) | null = null;
(window as unknown as { podiumDozent: unknown }).podiumDozent = {
	/** Stück abspielen bzw. anhalten, wenn es schon läuft; liefert, ob es jetzt spielt */
	async abspielen(url: string, start: number): Promise<boolean> {
		audio ??= new Audio();
		if (!audio.paused && audio.dataset.url === url) { audio.pause(); return false; }
		audio.dataset.url = url;
		audio.src = url;
		audio.addEventListener("loadedmetadata", () => { audio!.currentTime = start || 0; }, { once: true });
		try { await audio.play(); return true; } catch { return false; }
	},
	stoppen() { audio?.pause(); },
	/** Markdown-Eingabe mit Blazor verbinden: Änderungen und Enter gehen an die Komponente */
	eingabeVerbinden(el: MdInput | null, wert: string, ref: DotNetRef, mitEnter: boolean) {
		if (!el) return;
		el.value = wert ?? "";
		el.onValue = (v: string) => { void ref.invokeMethodAsync("Geaendert", v); };
		// Enter: sofort zur nächsten Antwort derselben Frage (ohne Umweg über den Server); nur nach der letzten legt Blazor eine neue an
		el.onEnter = mitEnter ? () => {
			const alle = [...(el.closest(".pd-frage")?.querySelectorAll<HTMLElement>(".pd-antwort md-input") ?? [])];
			const i = alle.indexOf(el);
			if (i >= 0 && i < alle.length - 1) alle[i + 1].querySelector("textarea")?.focus();
			else void ref.invokeMethodAsync("Enter");
		} : null;
	},
	/** Wert von außen setzen (z. B. Entwurf wiederhergestellt), ohne die Einfügemarke zu stören, wenn er gleich ist */
	eingabeSetzen(el: MdInput | null, wert: string) { if (el && el.value !== (wert ?? "")) el.value = wert ?? ""; },
	/** Einfügemarke in die Markdown-Eingabe bzw. ein Feld setzen und hinscrollen */
	fokus(ziel: HTMLElement | string | null) {
		const el = typeof ziel === "string" ? document.querySelector<HTMLElement>(ziel) : ziel;
		if (!el) return;
		el.scrollIntoView({ behavior: "smooth", block: "center" });
		(el.querySelector("textarea, input") as HTMLElement | null ?? el).focus();
	},
	/** Warnung beim Verlassen der Seite, solange es ungespeicherte Änderungen gibt */
	ungespeichert(an: boolean) { ungespeichert = an; },
	/** Strg+S (Mac: ⌘S) ruft „Speichern“ der Komponente auf; null meldet ab */
	speichernMit(ref: DotNetRef | null) {
		if (strgS) window.removeEventListener("keydown", strgS);
		strgS = null;
		if (!ref) return;
		strgS = (e: KeyboardEvent) => { if ((e.ctrlKey || e.metaKey) && !e.altKey && e.key.toLowerCase() === "s") { e.preventDefault(); void ref.invokeMethodAsync("Speichern"); } };
		window.addEventListener("keydown", strgS);
	},
	/** Entwurf im Browser (localStorage), damit bei Verbindungsabbruch nichts verloren geht */
	entwurfSichern(schluessel: string, json: string | null) { try { if (json) localStorage.setItem(schluessel, json); else localStorage.removeItem(schluessel); } catch { /* voll oder gesperrt */ } },
	entwurfLesen(schluessel: string): string | null { try { return localStorage.getItem(schluessel); } catch { return null; } },
};
