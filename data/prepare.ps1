<#
.SYNOPSIS
  Downloads the open data and clips it to Jeddah as GeoJSONSeq files for ShopFinder.Import.

.DESCRIPTION
  Needs GDAL (ogr2ogr) on PATH, built with the OSM driver and SpatiaLite
  (the OSGeo4W, QGIS or conda-forge GDAL builds all have both).

  Output (data/out):
    hexes.geojsonl      Kontur population hexagons (h3, population)
    pois_points.geojsonl / pois_polys.geojsonl   OSM shops, amenities, offices (polys -> point on surface)
    roads.geojsonl      OSM motorway / trunk / primary / secondary (+ links)
    districts.geojsonl  OSM neighbourhood polygons

.EXAMPLE
  ./prepare.ps1
  ./prepare.ps1 -DistrictAdminLevels "9,10" -SkipDownload
#>
param(
    # Jeddah bounding box (lon/lat, EPSG:4326): minX minY maxX maxY
    [double[]] $Bbox = @(39.05, 21.25, 39.40, 21.95),

    # Geofabrik has Saudi Arabia inside the "GCC States" extract.
    [string] $OsmUrl = "https://download.geofabrik.de/asia/gcc-states-latest.osm.pbf",

    # Kontur Saudi Arabia 400 m H3 GeoPackage (.gpkg or .gpkg.gz) from HDX:
    #   https://data.humdata.org/organization/kontur  -> "Saudi Arabia: Population Density for 400m H3 Hexagons"
    # Paste the direct file link here, or download it yourself into data/raw/.
    [string] $KonturUrl = "",

    # OSM admin_level for Jeddah neighbourhoods (10 covers ~97% of the population; 6-8 are larger areas or other cities).
    [string] $DistrictAdminLevels = "10",

    [switch] $SkipDownload
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$raw  = Join-Path $root "raw"
$out  = Join-Path $root "out"
New-Item -ItemType Directory -Force -Path $raw, $out | Out-Null

if (-not (Get-Command ogr2ogr -ErrorAction SilentlyContinue)) {
    throw "ogr2ogr not found. Install GDAL (OSGeo4W, QGIS or 'conda install -c conda-forge gdal')."
}

$pbf = Join-Path $raw "gcc-states-latest.osm.pbf"

# ---------- 1. Download ----------
if (-not $SkipDownload) {
    if (-not (Test-Path $pbf)) {
        Write-Host "Downloading OSM extract (~1 GB)..." -ForegroundColor Cyan
        Invoke-WebRequest -Uri $OsmUrl -OutFile $pbf
    }
    if ($KonturUrl) {
        $konturFile = Join-Path $raw ([IO.Path]::GetFileName(([Uri]$KonturUrl).AbsolutePath))
        if (-not (Test-Path $konturFile)) {
            Write-Host "Downloading Kontur population..." -ForegroundColor Cyan
            Invoke-WebRequest -Uri $KonturUrl -OutFile $konturFile
        }
    }
}

# Unzip any .gpkg.gz (GDAL can also read via /vsigzip/, but a plain file is faster to query)
Get-ChildItem $raw -Filter "kontur_population*.gpkg.gz" | ForEach-Object {
    $target = $_.FullName -replace '\.gz$', ''
    if (-not (Test-Path $target)) {
        Write-Host "Unzipping $($_.Name)..." -ForegroundColor Cyan
        $in = [IO.File]::OpenRead($_.FullName)
        $gz = New-Object IO.Compression.GZipStream($in, [IO.Compression.CompressionMode]::Decompress)
        $o  = [IO.File]::Create($target)
        $gz.CopyTo($o); $o.Close(); $gz.Close(); $in.Close()
    }
}

$kontur = Get-ChildItem $raw -Filter "kontur_population*.gpkg" | Select-Object -First 1
if (-not $kontur) { throw "No kontur_population*.gpkg in $raw. Download the Saudi Arabia file from HDX (see -KonturUrl)." }
if (-not (Test-Path $pbf)) { throw "No OSM extract at $pbf." }

$inv = [Globalization.CultureInfo]::InvariantCulture
# -spat is ignored by the OSM driver when -sql is used, so the SQL queries filter by bbox themselves.
$bboxSql = "MbrIntersects(geometry, BuildMbr($($Bbox[0].ToString($inv)), $($Bbox[1].ToString($inv)), $($Bbox[2].ToString($inv)), $($Bbox[3].ToString($inv))))"
$spat = @("-spat") + ($Bbox | ForEach-Object { $_.ToString([Globalization.CultureInfo]::InvariantCulture) }) + @("-spat_srs", "EPSG:4326")
$osmCfg = @("--config", "OSM_CONFIG_FILE", (Join-Path $root "osmconf.ini"), "--config", "OSM_USE_CUSTOM_INDEXING", "NO")

function Invoke-Ogr([string] $name, [string[]] $ogrArgs) {
    $file = Join-Path $out "$name.geojsonl"
    if (Test-Path $file) { Remove-Item $file }
    Write-Host "-> $name" -ForegroundColor Green
    & ogr2ogr -f GeoJSONSeq $file @ogrArgs
    if ($LASTEXITCODE -ne 0) { throw "ogr2ogr failed for $name" }
    $n = (Get-Content $file | Measure-Object -Line).Lines
    Write-Host "   $n features"
}

# ---------- 2. Population hexagons (Kontur is EPSG:3857) ----------
Invoke-Ogr "hexes" (@($kontur.FullName, "-t_srs", "EPSG:4326") + $spat + @("-select", "h3,population"))

# ---------- 3. POIs: points ----------
Invoke-Ogr "pois_points" ($osmCfg + @($pbf, "points") + $spat + @(
    "-where", "amenity IS NOT NULL OR shop IS NOT NULL OR office IS NOT NULL OR healthcare IS NOT NULL"))

# ---------- 4. POIs: polygons -> point on surface (malls, schools, hospitals are often areas) ----------
$polySql = @"
SELECT osm_id, osm_way_id, name, name_ar, name_en, amenity, shop, office, building, healthcare,
       ST_PointOnSurface(geometry) AS geometry
FROM multipolygons
WHERE $bboxSql AND (amenity IS NOT NULL OR shop IS NOT NULL OR office IS NOT NULL OR healthcare IS NOT NULL
   OR building IN ('retail','commercial','office','mall','school','hospital','university','mosque'))
"@
Invoke-Ogr "pois_polys" ($osmCfg + @($pbf) + $spat + @("-dialect", "SQLite", "-sql", $polySql))

# ---------- 5. Main roads ----------
Invoke-Ogr "roads" ($osmCfg + @($pbf, "lines") + $spat + @(
    "-select", "osm_id,name,highway",
    "-where", "highway IN ('motorway','motorway_link','trunk','trunk_link','primary','primary_link','secondary','secondary_link')"))

# ---------- 6. Districts ----------
$levels = ($DistrictAdminLevels -split ',' | ForEach-Object { "'$($_.Trim())'" }) -join ','
$distSql = @"
SELECT osm_id, osm_way_id, name, name_ar, name_en, admin_level, place, geometry
FROM multipolygons
WHERE $bboxSql AND boundary = 'administrative' AND admin_level IN ($levels)
"@
Invoke-Ogr "districts" ($osmCfg + @($pbf) + $spat + @("-dialect", "SQLite", "-sql", $distSql, "-nlt", "MULTIPOLYGON"))

Write-Host "`nDone. Open data/out/*.geojsonl in QGIS to check them, then run db/schema.sql and ShopFinder.Import." -ForegroundColor Cyan
