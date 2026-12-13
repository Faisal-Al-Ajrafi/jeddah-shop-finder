import axios from "axios";
import type { CategoryDto, DistrictCollection, ScoreResponse, Weights } from "./types";

export const api = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL || "",
  timeout: 60_000,
});

export const getCategories = async () => (await api.get<CategoryDto[]>("/api/categories")).data;

export const getDistricts = async () => (await api.get<DistrictCollection>("/api/districts")).data;

export const getScore = async (district: number, category: string, w: Weights) =>
  (await api.get<ScoreResponse>("/api/score", {
    params: { district, category, wDemand: w.demand, wCompetition: w.competition, wAccess: w.access },
  })).data;
