-- Run once as SYSTEM in FREEPDB1:
--   docker exec -it shopfinder-oracle sqlplus system/<ORACLE_PWD>@FREEPDB1 @/opt/shopfinder/db/create-user.sql
CREATE USER shopfinder IDENTIFIED BY "ShopFinder_123"
  DEFAULT TABLESPACE users QUOTA UNLIMITED ON users;
GRANT CREATE SESSION, CREATE TABLE, CREATE SEQUENCE, CREATE VIEW, CREATE PROCEDURE TO shopfinder;

-- Phase 1 check: Spatial works (distance in metres between two points in Jeddah, ~1.6 km)
SELECT SDO_GEOM.SDO_DISTANCE(
         SDO_GEOMETRY(2001, 4326, SDO_POINT_TYPE(39.1700, 21.5600, NULL), NULL, NULL),
         SDO_GEOMETRY(2001, 4326, SDO_POINT_TYPE(39.1850, 21.5550, NULL), NULL, NULL),
         0.05, 'unit=M') AS metres
FROM dual;
EXIT;
