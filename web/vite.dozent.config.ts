import { defineConfig } from "vite";
import path from "node:path";

// Zweiter, kleiner Build: Helfer für den Blazor-Dozentenbereich als wwwroot/dozent.js (IIFE, nach dem Haupt-Build,
// ohne wwwroot zu leeren). Quelle bleibt core/markdown.ts – Leinwand, Handy und Dozentenbereich zeigen Texte gleich.
export default defineConfig({
	build: {
		target: "es2022",
		outDir: path.join(import.meta.dirname, "..", "wwwroot"),
		emptyOutDir: false,
		copyPublicDir: false,
		lib: { entry: path.join(import.meta.dirname, "src", "dozent-global.ts"), name: "podiumMarkdownBundle", formats: ["iife"], fileName: () => "dozent.js" },
	},
});
