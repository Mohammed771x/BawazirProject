#!/bin/zsh
# Applies pending migrations to the production database, asking for what only
# the owner holds (docs/09-DEPLOYMENT.md). Nothing typed here is stored, echoed
# or put on a command line.
set -euo pipefail
cd "${0:A:h}"
export PATH="/usr/local/share/dotnet:$HOME/.dotnet/tools:/opt/homebrew/bin:$PATH"

# Hidden too: what Neon copies is a whole URL, with the password in it.
read -rs "host?Neon host or URL (hidden): "; print
host=${host#*@}; host=${host%%/*}; host=${host%%:*}   # a pasted URL is fine
host=${host//[[:space:]]/}
host=${host/-pooler/}           # DDL belongs on the direct connection
[[ $host == *.neon.tech ]] || { print "Not a Neon host."; exit 1 }
print "Host: $host"
read -rs "pw?Password of wordos_migrator (hidden): "; print
pw=${pw//[[:space:]]/}
[[ -n $pw ]] || { print "No password."; exit 1 }

# The migrations variable wins over the local user-secret; an empty one would
# silently migrate wordos_dev instead.
export ConnectionStrings__WordOsMigrations="Host=$host;Database=wordos;Username=wordos_migrator;Password=$pw;SSL Mode=Require"
export PGPASSWORD=$pw PGSSLMODE=require
db=(psql -h "$host" -U wordos_migrator -d wordos -v ON_ERROR_STOP=1 -qtA)
last='select "MigrationId" from "__EFMigrationsHistory" order by 1 desc limit 1'

print "Last migration there now: $($db -c $last)"
users=$($db -c 'select count(*) from users')
words=$($db -c 'select count(*) from words')

dotnet ef database update --project src/WordOs.Infrastructure --startup-project src/WordOs.Api

# A table made by wordos_migrator does not reach wordos_app by itself, and that
# shows only as a 500 once a learner touches it.
tables=(product_settings weekly_films daily_missions daily_mission_items
        supplemental_review_sessions supplemental_review_items word_reinforcement_history
        achievement_definitions user_achievements xp_transactions reward_steps reward_profiles
        user_notification_preferences notification_campaigns notification_logs notification_events)
for t in $tables; do
  $db -c "grant select, insert, update, delete on $t to wordos_app"
  $db -c "select '  $t: ' || case when has_table_privilege('wordos_app','$t','select')
    and has_table_privilege('wordos_app','$t','insert') and has_table_privilege('wordos_app','$t','update')
    and has_table_privilege('wordos_app','$t','delete') then 'ok' else 'NO ACCESS' end"
done

# A published report only needs a first-view receipt. Account deletion cascades.
$db -c 'grant select, insert, update (viewed_at, viewed_session_id) on weekly_reports to wordos_app'

print "Last migration now: $($db -c $last)"
print "Users $users -> $($db -c 'select count(*) from users'), words $words -> $($db -c 'select count(*) from words')"
print "DONE"
