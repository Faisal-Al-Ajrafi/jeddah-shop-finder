import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { CssBaseline, ThemeProvider, createTheme } from "@mui/material";
import { CacheProvider } from "@emotion/react";
import createCache from "@emotion/cache";
import { prefixer } from "stylis";
import rtlPlugin from "@mui/stylis-plugin-rtl";
import "@arcgis/core/assets/esri/themes/light/main.css";
import "./print.css";
import { configureArcGisSdk } from "./arcgis/sdk";
import MapPage from "./pages/MapPage";

configureArcGisSdk();

const queryClient = new QueryClient({
  defaultOptions: { queries: { staleTime: 5 * 60_000, retry: 1, refetchOnWindowFocus: false } },
});

// Right-to-left: MUI flips margins, paddings, sliders and icons for Arabic
const rtlCache = createCache({ key: "muirtl", stylisPlugins: [prefixer, rtlPlugin] });

const theme = createTheme({
  direction: "rtl",
  palette: { primary: { main: "#0b6e4f" } },
  typography: { fontFamily: '"Segoe UI", "Noto Kufi Arabic", "Noto Sans Arabic", Tahoma, sans-serif' },
});

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <CacheProvider value={rtlCache}>
      <QueryClientProvider client={queryClient}>
        <ThemeProvider theme={theme}>
          <CssBaseline />
          <MapPage />
        </ThemeProvider>
      </QueryClientProvider>
    </CacheProvider>
  </StrictMode>,
);
