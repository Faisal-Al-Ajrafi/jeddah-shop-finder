#!/usr/bin/env bash
# One-time database setup on the server, after "up -d --build". Run from the repo root:  bash deploy/setup.sh
set -euo pipefail
C="docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env"
source deploy/.env

echo "Waiting for Oracle to be ready (first start takes a few minutes)..."
until $C logs oracle 2>/dev/null | grep -q "DATABASE IS READY TO USE"; do sleep 10; done
sleep 5

echo "Creating app user..."
sed "s/ShopFinder_123/${APP_DB_PWD}/" db/create-user.sql > /tmp/create-user.sql
docker cp /tmp/create-user.sql "$($C ps -q oracle)":/tmp/create-user.sql
$C exec -T oracle sqlplus -s "system/${ORACLE_PWD}@localhost:1521/FREEPDB1" @/tmp/create-user.sql

echo "Creating tables..."
$C exec -T oracle sqlplus -s "shopfinder/${APP_DB_PWD}@localhost:1521/FREEPDB1" @/opt/shopfinder/db/schema.sql

echo "Loading Jeddah data..."
$C run --rm --no-deps --entrypoint dotnet api /app/import/ShopFinder.Import.dll /data/jeddah \
  "User Id=shopfinder;Password=${APP_DB_PWD};Data Source=oracle:1521/FREEPDB1"

echo "Pre-computing hexagon stats..."
$C exec -T oracle sqlplus -s "shopfinder/${APP_DB_PWD}@localhost:1521/FREEPDB1" @/opt/shopfinder/db/hex-stats.sql

$C restart api
echo "Done. Open https://${SITE_ADDRESS}"
