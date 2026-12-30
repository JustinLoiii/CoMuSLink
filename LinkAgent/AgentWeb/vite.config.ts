import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
// CefSharp 75 embeds Chromium 75. Keep the shipped bundle at ES2015 syntax;
// newer syntax in assistant-ui dependencies otherwise produces a blank page.
export default defineConfig({ plugins: [react()], base: "./", build: { target: "es2015", outDir: "dist", emptyOutDir: true } });
