import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    // Allow the temporary public link from "cloudflared tunnel --url http://localhost:5173"
    allowedHosts: [".trycloudflare.com"],
    // In dev, /api goes to the .NET API so no CORS setup is needed in the browser.
    proxy: { "/api": "http://localhost:5080" },
  },
});
