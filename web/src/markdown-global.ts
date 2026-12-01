// Markdown der Frage- und Antworttexte für den Dozentenbereich (Blazor): dieselbe Darstellung wie Leinwand und Handy
// (core/markdown.ts, inkl. Formeln als MathML), als eigenes Skript wwwroot/markdown.js (vite.markdown.config.ts).
import { mdPlain, mdToHtml } from "./core/markdown.ts";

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
};
