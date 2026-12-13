-- All districts with a simplified outline (20 m) for the map and the picker.
SELECT d.id,
       d.name_ar,
       d.name_en,
       SDO_UTIL.TO_GEOJSON(SDO_UTIL.SIMPLIFY(d.geom, 20, 0.05)) AS geojson
FROM districts d
ORDER BY NVL(d.name_ar, d.name_en)
