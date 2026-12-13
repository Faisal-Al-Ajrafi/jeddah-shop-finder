import GraphicsLayer from "@arcgis/core/layers/GraphicsLayer";
import SimpleFillSymbol from "@arcgis/core/symbols/SimpleFillSymbol";
import type Graphic from "@arcgis/core/Graphic";
import { geoJsonFeatures, graphicFromGeoJsonFeature } from "../arcgis/sdk";
import type { HexProps, ScoreResponse } from "../api/types";

/** Five class breaks on scoreN (0–1, normalised within the district): red = bad, green = good. */
export const SCORE_CLASSES = [
  { max: 0.2, color: "#d7191c", label: "ضعيف" },
  { max: 0.4, color: "#fdae61", label: "أقل من المتوسط" },
  { max: 0.6, color: "#ffffbf", label: "متوسط" },
  { max: 0.8, color: "#a6d96a", label: "جيد" },
  { max: 1.01, color: "#1a9641", label: "الأفضل" },
] as const;

export function colorFor(scoreN: number): string {
  return (SCORE_CLASSES.find((c) => scoreN < c.max) ?? SCORE_CLASSES[SCORE_CLASSES.length - 1]).color;
}

function symbolFor(p: HexProps, selected: boolean) {
  return new SimpleFillSymbol({
    color: hexWithAlpha(colorFor(p.scoreN), p.rank <= 5 ? 0.8 : 0.55),
    outline: selected
      ? { color: "#0b3d91", width: 3 }
      : p.rank <= 5
        ? { color: "#1b1b1b", width: 1.5 }
        : { color: [80, 80, 80, 0.35], width: 0.5 },
  });
}

function hexWithAlpha(hex: string, a: number): number[] {
  const n = parseInt(hex.slice(1), 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255, a];
}

export function createHexLayer() {
  return new GraphicsLayer({ id: "hexes", title: "تقييم المواقع" });
}

/** Replaces the layer content with the scored hexes; returns the graphics keyed by h3. */
export function renderHexes(layer: GraphicsLayer, data: ScoreResponse | undefined, selectedH3?: string | null) {
  layer.removeAll();
  const byH3 = new Map<string, Graphic>();
  for (const f of geoJsonFeatures(data?.hexes)) {
    const g = graphicFromGeoJsonFeature(f, symbolFor(f.properties, f.properties.h3 === selectedH3));
    if (!g) continue;
    layer.add(g);
    byH3.set(f.properties.h3, g);
  }
  return byH3;
}

export function restyle(byH3: Map<string, Graphic>, selectedH3: string | null) {
  for (const [h3, g] of byH3) g.symbol = symbolFor(g.attributes as HexProps, h3 === selectedH3);
}
