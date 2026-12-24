#!/usr/bin/env bash
# Быстрая проверка развёртывания. Запускать на ВМ после `docker compose up -d --build`.
# Использование: ./scripts/smoke.sh            (проверки с самой ВМ)
#                ./scripts/smoke.sh http://IP-ВМ:8080   (со второго устройства: проверка подмены заголовка)
ADMIN=http://127.0.0.1:8081
PHONE=${1:-http://127.0.0.1:8080}
ok=0; bad=0
code() { curl -s -o /dev/null -w '%{http_code}' "$@"; }
check() { # описание ожидаемый_код фактический_код
  if [ "$2" = "$3" ]; then echo "  OK   $1 ($3)"; ok=$((ok+1)); else echo "  FAIL $1: ожидали $2, получили $3"; bad=$((bad+1)); fi
}
has() { # описание текст страница
  if curl -s "$3" | grep -q "$2"; then echo "  OK   $1"; ok=$((ok+1)); else echo "  FAIL $1: нет «$2»"; bad=$((bad+1)); fi
}

echo "1. Админ-страницы на ВМ (порт 8081)"
for p in Overview Cards Access Audit Import; do check "/$p" 200 "$(code $ADMIN/$p)"; done

echo "2. Отчёт импорта показывает три некорректные строки"
for k in А-121 А-122 1060; do has "ошибка $k в отчёте" "$k" "$ADMIN/Import"; done

echo "3. Подмена заголовков с клиентского порта не даёт админки"
check "X-Forwarded-For: 127.0.0.1 + канал local" 403 \
  "$(code -H 'X-Forwarded-For: 127.0.0.1' -H 'X-FitVM-Channel: local' $PHONE/Access)"
check "клиентский порт не открывает /Import" 403 "$(code $PHONE/Import)"

echo "4. Заголовки безопасности"
for h in X-Content-Type-Options X-Frame-Options Content-Security-Policy Referrer-Policy; do
  if curl -sI $ADMIN/Overview | grep -qi "^$h:"; then echo "  OK   $h"; ok=$((ok+1)); else echo "  FAIL нет $h"; bad=$((bad+1)); fi
done
if curl -sI $ADMIN/Overview | grep -qi '^Server: nginx/'; then echo "  FAIL версия nginx видна"; bad=$((bad+1)); else echo "  OK   версия nginx скрыта"; ok=$((ok+1)); fi

echo "5. Отказы попали в журнал"
has "в журнале есть записи 403" "Отказ в доступе" "$ADMIN/Audit?status=403"

echo; echo "Итого: успешно $ok, ошибок $bad"; [ "$bad" = 0 ]
