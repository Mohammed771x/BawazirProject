#!/bin/bash
# Applies pending migrations to the production database (docs/09-DEPLOYMENT.md §1).
#
# Run it yourself: it asks for the wordos_migrator connection string, which
# holds a password, and never stores or prints it.
set -euo pipefail
export PATH="$PATH:/usr/local/share/dotnet:$HOME/.dotnet/tools"
cd "$(dirname "$0")/.."

trim() { printf '%s' "$1" | tr -d '[:space:]'; }

# Neon → Connect → database wordos, role wordos_migrator → "Copy snippet".
echo 'Paste the Neon connection string for wordos_migrator, then Enter.'
printf 'It stays hidden: '; read -rs pasted; echo
pasted=$(trim "$pasted")
# Neon may copy it wrapped as: psql 'postgresql://…'
pasted=${pasted#psql}; pasted=${pasted//\'/}; pasted=${pasted//\"/}
if [[ ! "$pasted" =~ ^postgres(ql)?://([^:]+):([^@]+)@([^/:]+)(:[0-9]+)?/([^?]+) ]]; then
  echo "That is not a connection string with a password in it. Nothing was changed."; exit 1
fi
user=${BASH_REMATCH[2]}; password=${BASH_REMATCH[3]}; host=${BASH_REMATCH[4]}; database=${BASH_REMATCH[6]}
unset pasted
host=${host/-pooler/}   # DDL belongs on the direct host

[[ "$host" == *.neon.tech ]] || { echo "$host is not a Neon host. Nothing was changed."; exit 1; }
[ "$user" = wordos_migrator ] || { echo "Role is $user; choose wordos_migrator. Nothing was changed."; exit 1; }
[ "$database" = wordos ] || { echo "Database is $database; choose wordos. Nothing was changed."; exit 1; }

export PGPASSWORD="$password"
url="host=$host dbname=wordos user=wordos_migrator sslmode=require"
last() { psql "$url" -Atc 'select "MigrationId" from "__EFMigrationsHistory" order by 1 desc limit 1'; }

echo "Connecting…"
before=$(last) || { echo "Could not connect. Nothing was changed."; exit 1; }
echo "Last migration in production: $before"
echo "Pending:"
pending=0
for f in src/WordOs.Infrastructure/Persistence/Migrations/2*.Designer.cs; do
  id=$(basename "$f" .Designer.cs)
  if [[ "$id" > "$before" ]]; then echo "  $id"; pending=$((pending + 1)); fi
done
[ "$pending" -gt 0 ] || { echo "  none — production is up to date."; exit 0; }

printf 'Apply to %s/wordos? Type yes: ' "$host"; read -r answer
[ "$(trim "$answer")" = yes ] || { echo "Nothing was changed."; exit 1; }

ConnectionStrings__WordOsMigrations="Host=$host;Database=wordos;Username=wordos_migrator;Password=$password;SSL Mode=Require;Command Timeout=300" \
  dotnet ef database update --project src/WordOs.Infrastructure --startup-project src/WordOs.Api

echo
echo "Last migration in production now: $(last)"
echo "MIGRATION COMPLETE"
