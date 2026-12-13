-- Jeddah Shop Finder schema (Oracle Database Free 23ai, Oracle Spatial)
-- Run as the app user (see README: create user SHOPFINDER first).
-- All geometries are WGS84 (SRID 4326); distances use unit=M (geodetic).

BEGIN
  FOR t IN (SELECT table_name FROM user_tables
            WHERE table_name IN ('HEXES','POIS','ROADS','DISTRICTS')) LOOP
    EXECUTE IMMEDIATE 'DROP TABLE ' || t.table_name || ' CASCADE CONSTRAINTS PURGE';
  END LOOP;
END;
/

DELETE FROM user_sdo_geom_metadata WHERE table_name IN ('HEXES','POIS','ROADS','DISTRICTS');
COMMIT;

-- Kontur population hexagons (H3 res 8, ~400 m). Also the scoring grid.
CREATE TABLE hexes (
  h3          VARCHAR2(20) PRIMARY KEY,
  population  NUMBER(12,2) DEFAULT 0 NOT NULL,
  geom        SDO_GEOMETRY NOT NULL
);

-- OSM points of interest. category is set by ShopFinder.Import from the C# category map:
-- business categories (cafe, restaurant, pharmacy, grocery, barber, laundry)
-- and anchor categories (mall, school, university, hospital, clinic, mosque, office).
CREATE TABLE pois (
  id        NUMBER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  osm_id    VARCHAR2(40),
  category  VARCHAR2(30) NOT NULL,
  name      NVARCHAR2(300),
  geom      SDO_GEOMETRY NOT NULL
);
CREATE INDEX pois_category_ix ON pois (category);

-- Main roads only (motorway / trunk / primary / secondary + links), filtered in prepare.ps1.
CREATE TABLE roads (
  id       NUMBER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  osm_id   VARCHAR2(40),
  highway  VARCHAR2(30) NOT NULL,
  name     NVARCHAR2(300),
  geom     SDO_GEOMETRY NOT NULL
);

-- Jeddah neighbourhoods
CREATE TABLE districts (
  id       NUMBER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  osm_id   VARCHAR2(40),
  name_ar  NVARCHAR2(200),
  name_en  VARCHAR2(200),
  geom     SDO_GEOMETRY NOT NULL
);

-- Spatial metadata: geodetic bounds, tolerance 0.05 m
INSERT INTO user_sdo_geom_metadata (table_name, column_name, diminfo, srid)
SELECT t.column_value, 'GEOM',
       SDO_DIM_ARRAY(SDO_DIM_ELEMENT('Longitude', -180, 180, 0.05),
                     SDO_DIM_ELEMENT('Latitude',   -90,  90, 0.05)),
       4326
FROM TABLE(sys.odcivarchar2list('HEXES','POIS','ROADS','DISTRICTS')) t;
COMMIT;

CREATE INDEX hexes_sx     ON hexes (geom)     INDEXTYPE IS MDSYS.SPATIAL_INDEX_V2 PARAMETERS ('layer_gtype=POLYGON');
CREATE INDEX pois_sx      ON pois (geom)      INDEXTYPE IS MDSYS.SPATIAL_INDEX_V2 PARAMETERS ('layer_gtype=POINT');
CREATE INDEX roads_sx     ON roads (geom)     INDEXTYPE IS MDSYS.SPATIAL_INDEX_V2 PARAMETERS ('layer_gtype=LINE');
CREATE INDEX districts_sx ON districts (geom) INDEXTYPE IS MDSYS.SPATIAL_INDEX_V2;

EXIT;
