# Jeddah Shop Finder

A personal GIS site-selection app. Pick a business type and a Jeddah district, and every ~400 m
hexagon gets a score for demand, competition and road access. The app then lists the top 5 spots.

**Stack:** Oracle Database Free (Spatial) in Docker · .NET 10 Web API · React 19 + Vite + MUI + TanStack Query ·
ArcGIS Maps SDK for JS (`@arcgis/core` 5.x) · open data from OpenStreetMap and Kontur Population.

```
docker-compose.yml          Oracle Free
data/prepare.ps1            download + clip to Jeddah with ogr2ogr → data/out/*.geojsonl
data/osmconf.ini            OSM driver config (exposes amenity/shop/office/... as columns)
db/create-user.sql          app user + Spatial smoke check
db/schema.sql               HEXES, POIS, ROADS, DISTRICTS + SDO metadata + spatial indexes
backend/ShopFinder.Core     category map (OSM tags → category) + ScoreCalculator
backend/ShopFinder.Import   console: GeoJSONSeq → Oracle
backend/ShopFinder.Api      GET /api/categories, /api/districts, /api/score, /api/health
backend/ShopFinder.Tests    xUnit: score order on fixture data, tag classification
frontend/                   map page, hex layer, top-5 panel, details, print report, Playwright smoke test
```

## Phase 1: Setup

You need Docker Desktop, the .NET 10 SDK, Node 20 or later, GDAL (`ogr2ogr`, for example from OSGeo4W or QGIS), and PowerShell 7.

1. **ArcGIS key:** create a free ArcGIS Location Platform account at https://location.arcgis.com and
   make an API key with the *Basemap styles* privilege. Put it in `frontend/.env.local`:
   ```
   VITE_ARCGIS_API_KEY=your_key
   ```
   If you never turn on pay-as-you-go, the key stops at the free limit and you are never billed.
2. **Oracle:**
   ```bash
   cp .env.example .env
   docker login container-registry.oracle.com     # free Oracle account; accept the licence for "database/free"
   docker compose up -d                           # first start takes a few minutes
   docker exec -it shopfinder-oracle sqlplus system/ShopFinder_123@FREEPDB1 @/opt/shopfinder/db/create-user.sql
   ```
   The last query prints about 1650 (metres), which shows that Spatial works.

## Phase 2: Data

1. Download the **Saudi Arabia** Kontur file (*Population Density for 400m H3 Hexagons*) from
   https://data.humdata.org/organization/kontur into `data/raw/` (keep the `.gpkg.gz`; the script unzips it).
   You can also pass its link: `./prepare.ps1 -KonturUrl <link>`.
2. Run the data prep script. It downloads the Geofabrik GCC extract (~1 GB, which includes Saudi Arabia) and clips it:
   ```powershell
   cd data
   ./prepare.ps1
   ```
3. Create the tables:
   ```bash
   docker exec -it shopfinder-oracle sqlplus shopfinder/ShopFinder_123@FREEPDB1 @/opt/shopfinder/db/schema.sql
   ```
4. Load the data:
   ```bash
   cd backend
   dotnet run --project ShopFinder.Import -- ../data/out
   ```
   This prints the row counts. Every table should be above 0.
5. Open `data/out/*.geojsonl` in QGIS and check that the layers line up over Jeddah.
   **Districts:** if the neighbourhoods look wrong, change `-DistrictAdminLevels` (default `"9,10"`), then re-run steps 2 and 4.

## Phase 3: Tune the scoring

`backend/ShopFinder.Api/Scoring/ScoreQuery.sql` returns the raw numbers for each hexagon:
population, anchors within 500 m by type, same-category competitors within 500 m, and the distance to the nearest main road.
`ShopFinder.Core/ScoreCalculator.cs` then normalises them within the district (min-max) and scores them:

```
demand = 0.6 · population_n + 0.4 · anchors_n      (anchor weights: mall 5, hospital 4, university 4, school 2, clinic/mosque/office 1)
score  = 0.45 · demand − 0.35 · competition_n + 0.20 · (1 − road_distance_n)
```

To try the SQL in SQL Developer or VS Code, bind `:district_id` and `:category`, then compare the top café spots
with a district you know (for example, Al-Rawdah).

## Phases 4–5: Run it

```bash
cd backend && dotnet test                       # tests
cd backend && dotnet run --project ShopFinder.Api   # http://localhost:5080
cd frontend && npm install && npm run dev            # http://localhost:5173 (Vite sends /api to the API)
cd frontend && npx playwright install chromium && npm run e2e   # the smoke test uses a mocked API, so no DB is needed
```

## Phase 6: Report

Click **Print report**. The app takes a screenshot of the map first, because the WebGL map does not print,
and the print stylesheet lays out the panel and the map on an A4 landscape page. In the print dialog, choose *Save as PDF*.

## Notes and limits

- OSM shop coverage in Jeddah is incomplete, so competitor counts are low. Treat the score as a guide, not a verdict.
- The API uses plain ADO.NET (`Oracle.ManagedDataAccess.Core`) rather than EF Core, because it only runs two raw spatial queries.
  Add EF Core when you need entities (for example, rent listings).
- Not in the MVP: weight sliders, rent listings, drawing your own area, login, deployment.
- Data attribution: © OpenStreetMap contributors (ODbL); Kontur Population (CC BY 4.0).
