#!/bin/sh
# Applies db/migrations/*.sql in order, each once. Connection from PGHOST, PGUSER, PGPASSWORD, PGDATABASE.
set -eu
export PGOPTIONS="-c client_min_messages=warning"
psql -v ON_ERROR_STOP=1 -q -c "CREATE TABLE IF NOT EXISTS schema_migrations (version text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now())"
for file in /migrations/*.sql; do
  version=$(basename "$file" .sql)
  if [ -z "$(psql -tAc "SELECT 1 FROM schema_migrations WHERE version = '$version'")" ]; then
    echo "Applying $version"
    { cat "$file"; echo; echo "INSERT INTO schema_migrations (version) VALUES ('$version');"; } \
      | psql -v ON_ERROR_STOP=1 -q --single-transaction
  fi
done
