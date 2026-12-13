-- Raw site metrics for every hexagon whose centre lies in one district.
-- Binds: :district_id (number), :category (business key, e.g. 'pharmacy')
-- Reads the tables built by db/hex-stats.sql, so the only spatial work here is
-- finding the hexagons inside the district. Scoring is in ShopFinder.Core.ScoreCalculator.
WITH sel AS (
  -- a hexagon belongs to the district its centre falls in (no double-counting at borders)
  SELECT h.h3, h.population, h.geom
  FROM hexes h, districts d, hex_stats s
  WHERE d.id = :district_id
    AND SDO_ANYINTERACT(h.geom, d.geom) = 'TRUE'
    AND s.h3 = h.h3
    AND SDO_GEOM.RELATE(d.geom, 'ANYINTERACT',
          SDO_GEOMETRY(2001, 4326, SDO_POINT_TYPE(s.lon, s.lat, NULL), NULL, NULL), 0.05) = 'TRUE'
),
cnt AS (
  SELECT c.h3,
         SUM(CASE c.category WHEN 'mall'       THEN c.n ELSE 0 END) AS mall_n,
         SUM(CASE c.category WHEN 'hospital'   THEN c.n ELSE 0 END) AS hospital_n,
         SUM(CASE c.category WHEN 'university' THEN c.n ELSE 0 END) AS university_n,
         SUM(CASE c.category WHEN 'school'     THEN c.n ELSE 0 END) AS school_n,
         SUM(CASE c.category WHEN 'clinic'     THEN c.n ELSE 0 END) AS clinic_n,
         SUM(CASE c.category WHEN 'mosque'     THEN c.n ELSE 0 END) AS mosque_n,
         SUM(CASE c.category WHEN 'office'     THEN c.n ELSE 0 END) AS office_n,
         SUM(CASE WHEN c.category = :category  THEN c.n ELSE 0 END) AS competitors
  FROM hex_poi_counts c
  WHERE c.h3 IN (SELECT h3 FROM sel)
  GROUP BY c.h3
)
SELECT sel.h3,
       sel.population,
       NVL(cnt.mall_n, 0)       AS mall_n,
       NVL(cnt.hospital_n, 0)   AS hospital_n,
       NVL(cnt.university_n, 0) AS university_n,
       NVL(cnt.school_n, 0)     AS school_n,
       NVL(cnt.clinic_n, 0)     AS clinic_n,
       NVL(cnt.mosque_n, 0)     AS mosque_n,
       NVL(cnt.office_n, 0)     AS office_n,
       NVL(cnt.competitors, 0)  AS competitors,
       s.road_m,
       s.road_name,
       s.lon,
       s.lat,
       SDO_UTIL.TO_GEOJSON(sel.geom) AS geojson
FROM sel
JOIN hex_stats s ON s.h3 = sel.h3
LEFT JOIN cnt    ON cnt.h3 = sel.h3
