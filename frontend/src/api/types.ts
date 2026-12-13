import type { GeoJsonFeature, GeoJsonFeatureCollection } from "../arcgis/sdk";

export interface CategoryDto {
  key: string;
  labelEn: string;
  labelAr: string;
}

export interface DistrictProps {
  id: number;
  nameAr: string | null;
  nameEn: string | null;
}

export interface HexProps {
  h3: string;
  rank: number;
  score: number;
  /** 0–1 on a fixed scale, comparable between districts (shown as the score) */
  scoreAbs: number;
  scoreN: number;
  demandN: number;
  competitionN: number;
  accessN: number;
  population: number;
  competitors: number;
  anchorWeight: number;
  anchors: Record<string, number>;
  roadMeters: number | null;
  roadName: string | null;
  lon: number;
  lat: number;
}

/** Relative importance of each factor, 0–100 (the API scales them to sum to 1). */
export interface Weights {
  demand: number;
  competition: number;
  access: number;
}

export const DEFAULT_WEIGHTS: Weights = { demand: 45, competition: 35, access: 20 };

export interface ScoreResponse {
  district: number;
  category: string;
  weights: { demand: number; competition: number; access: number };
  hexes: GeoJsonFeatureCollection<HexProps>;
  top5: HexProps[];
}

export type DistrictFeature = GeoJsonFeature<DistrictProps>;
export type DistrictCollection = GeoJsonFeatureCollection<DistrictProps>;
