import esriConfig from "@arcgis/core/config";
import Graphic from "@arcgis/core/Graphic";
import Polygon from "@arcgis/core/geometry/Polygon";
import Point from "@arcgis/core/geometry/Point";
import type { SymbolUnion } from "@arcgis/core/symbols/types";

/** Minimal GeoJSON types (WGS84). */
export interface GeoJsonGeometry {
  type: "Point" | "Polygon" | "MultiPolygon" | string;
  coordinates: unknown;
}
export interface GeoJsonFeature<P = Record<string, unknown>> {
  type: "Feature";
  id?: string | number;
  properties: P;
  geometry: GeoJsonGeometry | null;
}
export interface GeoJsonFeatureCollection<P = Record<string, unknown>> {
  type: "FeatureCollection";
  features: GeoJsonFeature<P>[];
}

/** Sets the ArcGIS Location Platform API key (basemap styles). Call once before creating a map. */
export function configureArcGisSdk() {
  const key = import.meta.env.VITE_ARCGIS_API_KEY as string | undefined;
  if (key) esriConfig.apiKey = key;
  else console.warn("VITE_ARCGIS_API_KEY is not set: the basemap will not load.");
}

const WGS84 = { wkid: 4326 };

/** GeoJSON geometry → ArcGIS geometry (Point, Polygon, MultiPolygon). */
export function geometryFromGeoJson(g: GeoJsonGeometry | null): Point | Polygon | null {
  if (!g) return null;
  switch (g.type) {
    case "Point": {
      const [x, y] = g.coordinates as number[];
      return new Point({ x, y, spatialReference: WGS84 });
    }
    case "Polygon":
      return new Polygon({ rings: g.coordinates as number[][][], spatialReference: WGS84 });
    case "MultiPolygon":
      return new Polygon({ rings: (g.coordinates as number[][][][]).flat(), spatialReference: WGS84 });
    default:
      return null;
  }
}

/** One GeoJSON feature → ArcGIS Graphic, with the properties copied to attributes. */
export function graphicFromGeoJsonFeature<P extends object>(f: GeoJsonFeature<P>, symbol?: SymbolUnion): Graphic | null {
  const geometry = geometryFromGeoJson(f.geometry);
  if (!geometry) return null;
  return new Graphic({ geometry, symbol, attributes: { ...f.properties } });
}

/** Safely returns the features of a collection. */
export function geoJsonFeatures<P>(fc: GeoJsonFeatureCollection<P> | null | undefined): GeoJsonFeature<P>[] {
  return fc?.features?.filter((f) => f && f.geometry) ?? [];
}
