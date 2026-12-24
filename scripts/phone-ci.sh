#!/usr/bin/env bash
# Только для новой изолированной БД GitHub Actions. Реальных телефонов здесь нет.
set -eu
test "$GITHUB_ACTIONS" = true
query() { docker compose exec -T db psql -U fitvm -v ON_ERROR_STOP=1 -Atc "$1"; }
key=$(openssl rand -hex 32)
digest=$(printf '%s' "$key" | xxd -r -p | sha256sum | cut -d' ' -f1 | tr 'a-f' 'A-F')
query "INSERT INTO devices VALUES ('172.29.73.20','У-101','CI',now()+interval '1 hour',false);
       INSERT INTO phone_access VALUES (true,'172.29.73.20','$digest');"

docker run --rm --network fitvm_front --ip 172.29.73.20 -e KEY="$key" nginx:alpine sh -ec '
  mobile="Android Mobile"
  wget -q -U "$mobile" --header "Cookie: FitVM.Phone=$KEY" -O /dev/null http://nginx/Club
  if wget -U "$mobile" -O /dev/null http://nginx/Club; then exit 1; fi
  if wget -U "Desktop" --header "Cookie: FitVM.Phone=$KEY" -O /dev/null http://nginx/Club; then exit 1; fi
  if wget -U "$mobile" --header "Cookie: FitVM.Phone=$KEY" -O /dev/null http://nginx/Access; then exit 1; fi
  if wget -O /dev/null http://nginx:81/Overview; then exit 1; fi
'
docker run --rm --network fitvm_front --ip 172.29.73.21 -e KEY="$key" nginx:alpine sh -ec '
  for i in 1 2 3 4 5; do
    if wget -U "Android Mobile" --header "Cookie: FitVM.Phone=$KEY" -O /dev/null http://nginx/Club; then exit 1; fi
  done
'
query "SELECT ip,actor,action,status,result FROM audit WHERE ip IN ('172.29.73.20','172.29.73.21') ORDER BY id"
test "$(query "SELECT count(*) FROM audit WHERE ip='172.29.73.20' AND status=200 AND actor='У-101'")" = 1
test "$(query "SELECT count(*) FROM audit WHERE ip='172.29.73.20' AND status=403")" = 4
test "$(query "SELECT count(*) FROM audit WHERE ip='172.29.73.21' AND status=403 AND action='GET /Club'")" = 5
