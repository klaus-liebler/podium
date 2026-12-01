import { defineConfig } from "vite";
import path from "node:path";

// Zweiter, kleiner Build: Markdown-Darstellung für den Blazor-Dozentenbereich als wwwroot/markdown.js (IIFE, nach dem Haupt-Build,
// ohne wwwroot zu leeren). Quelle bleibt core/markdown.ts – Leinwand, Handy und Dozentenbereich zeigen Texte gleich.
export default defineConfig({
	build: {
		target: "es2022",
		outDir: path.join(import.meta.dirname, "..", "wwwroot"),
		emptyOutDir: false,
		copyPublicDir: false,
		lib: { entry: path.join(import.meta.dirname, "src", "markdown-global.ts"), name: "podiumMarkdownBundle", formats: ["iife"], fileName: () => "markdown.js" },
	},
});
