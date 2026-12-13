-- Precompute per-hexagon metrics ONCE (run after every ShopFinder.Import).
-- Nothing here depends on the user's choice, so the score request becomes a fast lookup.
--   HEX_POI_COUNTS: POIs within 500 m of the hexagon centre, per category (anchors + competitors)
--   HEX_STATS:      hexagon centre + distance/name of the nearest main road
-- Run:
--   docker exec -it shopfinder-oracle sqlplus shopfinder/ShopFinder_123@FREEPDB1 '@/opt/shopfinder/db/hex-stats.sql'
SET SERVEROUTPUT ON
SET TIMING ON

BEGIN
  FOR t IN (SELECT table_name FROM user_tables WHERE table_name IN ('HEX_POI_COUNTS','HEX_STATS')) LOOP
    EXECUTE IMMEDIATE 'DROP TABLE ' || t.table_name || ' PURGE';
  END LOOP;
END;
/

CREATE TABLE hex_poi_counts (
  h3        VARCHAR2(20) NOT NULL,
  category  VARCHAR2(30) NOT NULL,
  n         NUMBER NOT NULL,
  CONSTRAINT hex_poi_counts_pk PRIMARY KEY (h3, category)
);

CREATE TABLE hex_stats (
  h3         VARCHAR2(20) PRIMARY KEY,
  lon        NUMBER,
  lat        NUMBER,
  road_m     NUMBER,
  road_name  NVARCHAR2(300)
);

-- Same lookups as a single-row test, with INDEX hints: INSERT ... SELECT and
-- ORDER BY + ROWNUM forms made Oracle skip the spatial index (hours instead of seconds).
DECLARE
  c SDO_GEOMETRY; m NUMBER; nm NVARCHAR2(300); i PLS_INTEGER := 0;
BEGIN
  FOR h IN (SELECT h3, geom FROM hexes) LOOP
    c := SDO_GEOM.SDO_CENTROID(h.geom, 0.05);
    FOR r IN (SELECT /*+ INDEX(p pois_sx) */ p.category, COUNT(*) AS n
              FROM pois p
              WHERE SDO_WITHIN_DISTANCE(p.geom, c, 'distance=500 unit=M') = 'TRUE'
              GROUP BY p.category) LOOP
      INSERT INTO hex_poi_counts (h3, category, n) VALUES (h.h3, r.category, r.n);
    END LOOP;
    SELECT /*+ INDEX(r roads_sx) */ MIN(SDO_NN_DISTANCE(1)) INTO m
    FROM roads r WHERE SDO_NN(r.geom, c, 'sdo_num_res=1 unit=M', 1) = 'TRUE';
    -- name of the closest NAMED main road (the very nearest is often an unnamed ramp)
    nm := NULL;
    IF m IS NOT NULL THEN
      SELECT /*+ INDEX(r roads_sx) */
             MIN(r.name) KEEP (DENSE_RANK FIRST ORDER BY SDO_GEOM.SDO_DISTANCE(r.geom, c, 0.05, 'unit=M'))
      INTO nm
      FROM roads r
      WHERE SDO_WITHIN_DISTANCE(r.geom, c, 'distance=' || TO_CHAR(ROUND(m) + 300) || ' unit=M') = 'TRUE'
        AND r.name IS NOT NULL;
    END IF;
    INSERT INTO hex_stats VALUES (h.h3, c.sdo_point.x, c.sdo_point.y, m, nm);
    i := i + 1;
    IF MOD(i, 100) = 0 THEN COMMIT; END IF;
  END LOOP;
  COMMIT;
  DBMS_OUTPUT.PUT_LINE('Finished: ' || i || ' hexagons');
END;
/

BEGIN DBMS_STATS.GATHER_TABLE_STATS(USER, 'HEX_POI_COUNTS'); DBMS_STATS.GATHER_TABLE_STATS(USER, 'HEX_STATS'); END;
/
SELECT COUNT(*) AS hex_stats_rows FROM hex_stats;
EXIT;
