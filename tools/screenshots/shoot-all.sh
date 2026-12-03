#!/bin/zsh
# 3 つの業種プリセットを順に起動して、スクリーンショットを撮り直す。
# 使い方: ./shoot-all.sh        （ヨガは予約の流れの全部、美容室は外部サイト連携、整体は主な画面だけ）
# 撮る前にプリセットごとの DB（App_Data/booking-<preset>.db）を消すので、毎回同じサンプルの状態から撮れる。
set -eu
cd "$(dirname "$0")"
ROOT=$(cd ../.. && pwd)
APP="$ROOT/src/BookingManager"
export DOTNET_ROOT=${DOTNET_ROOT:-$HOME/.dotnet}
export PATH="$DOTNET_ROOT:$PATH"
[ -d node_modules ] || npm ci
npx playwright install chromium >/dev/null

(cd "$APP" && dotnet build -v q -clp:NoSummary)
for preset in yoga salon seitai; do
  rm -f "$APP/App_Data/booking-$preset.db" "$APP/App_Data/booking-$preset.db-shm" "$APP/App_Data/booking-$preset.db-wal"
  rm -rf "$ROOT/docs/screenshots/$preset"
  # Development で起動（Production だと CSS などの静的ファイルが読み込まれない）
  (cd "$APP" && Shop__Preset=$preset Mail__ReminderEnabled=false dotnet run --no-build --launch-profile http >/tmp/booking-$preset.log 2>&1) &
  for i in {1..60}; do curl -fs http://localhost:5224/ >/dev/null && break; sleep 1; done
  case $preset in
    yoga) node shoot.mjs http://localhost:5224 $preset full ;;
    salon) node shoot.mjs http://localhost:5224 $preset channels ;;
    *) node shoot.mjs http://localhost:5224 $preset ;;
  esac
  pkill -f "BookingManager" || true
  sleep 1
done
echo "docs/screenshots/ に保存しました"
