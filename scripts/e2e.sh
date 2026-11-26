#!/usr/bin/env bash
# Test de bout en bout : API -> PostgreSQL -> outbox -> RabbitMQ -> NotifyHub -> SQL Server,
# puis back-office, métriques Prometheus et traces Jaeger.
# Prérequis : la stack Docker Compose est démarrée.
set -euo pipefail
API=${API:-http://localhost:5000}
HUB=${HUB:-http://localhost:5001}
WEB=${WEB:-http://localhost:5002}
PROMETHEUS=${PROMETHEUS:-http://localhost:9090}
JAEGER=${JAEGER:-http://localhost:16686}
GRAFANA=${GRAFANA:-http://localhost:3000}

wait_for() {
  for i in $(seq 1 60); do curl -sf "$1" > /dev/null && return 0; sleep 3; done
  echo "❌ $1 ne répond pas"; exit 1
}
echo "⏳ Attente des services…"; wait_for "$API/health"; wait_for "$HUB/health"; wait_for "$WEB/health"

echo "🔑 Authentification"
TOKEN=$(curl -sf -X POST "$API/api/auth/token" -H "Content-Type: application/json" \
  -d '{"username":"vendeur","password":"vendeur123"}' | jq -r .accessToken)
AUTH=(-H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json")

echo "🔒 Sans jeton : 401 attendu"
test "$(curl -s -o /dev/null -w '%{http_code}' "$API/api/products")" = "401"

echo "🔒 Un vendeur ne peut pas créer de produit : 403 attendu"
test "$(curl -s -o /dev/null -w '%{http_code}' "${AUTH[@]}" -X POST "$API/api/products" \
  -d '{"sku":"X1","name":"Test","unitPrice":10,"stockQuantity":1}')" = "403"

echo "🔎 Recherche paginée"
PAGE=$(curl -sf "${AUTH[@]}" "$API/api/products?search=clavier&pageSize=5")
test "$(echo "$PAGE" | jq .totalCount)" -ge 1 && echo "   $(echo "$PAGE" | jq .totalCount) résultat(s) ✓"
PRODUCT=$(echo "$PAGE" | jq -r '.items[] | select(.sku=="CLV-001") | .id')
STOCK_BEFORE=$(curl -sf "${AUTH[@]}" "$API/api/products/$PRODUCT" | jq .stockQuantity)

echo "🛒 Commande de 2 claviers"
ORDER=$(curl -sf "${AUTH[@]}" -X POST "$API/api/orders" \
  -d "{\"customerEmail\":\"client@exemple.ma\",\"items\":[{\"productId\":\"$PRODUCT\",\"quantity\":2}]}")
ORDER_ID=$(echo "$ORDER" | jq -r .id); REFERENCE=$(echo "$ORDER" | jq -r .reference)
STOCK_AFTER=$(curl -sf "${AUTH[@]}" "$API/api/products/$PRODUCT" | jq .stockQuantity)
test "$STOCK_AFTER" -eq $((STOCK_BEFORE - 2)) && echo "   stock : $STOCK_BEFORE -> $STOCK_AFTER ✓"

echo "🧾 Journal : la vente apparaît avec sa référence et son auteur"
curl -sf "${AUTH[@]}" "$API/api/products/$PRODUCT/movements" \
  | jq -e --arg r "$REFERENCE" '.items[0] | .type == "Sale" and .quantity == -2 and .reference == $r and .performedBy == "vendeur"' > /dev/null
echo "   ✓"

echo "🔁 Idempotence : même requête et même clé envoyées deux fois"
KEY=$(cat /proc/sys/kernel/random/uuid)
BODY="{\"customerEmail\":\"client@exemple.ma\",\"items\":[{\"productId\":\"$PRODUCT\",\"quantity\":1}]}"
FIRST=$(curl -sf "${AUTH[@]}" -H "Idempotency-Key: $KEY" -X POST "$API/api/orders" -d "$BODY" | jq -r .id)
REPLAY_HEADERS=$(curl -sf -D - -o /tmp/replay.json "${AUTH[@]}" -H "Idempotency-Key: $KEY" -X POST "$API/api/orders" -d "$BODY")
test "$(jq -r .id /tmp/replay.json)" = "$FIRST"
echo "$REPLAY_HEADERS" | grep -qi "^idempotent-replayed: true"
test "$(curl -sf "${AUTH[@]}" "$API/api/products/$PRODUCT" | jq .stockQuantity)" -eq $((STOCK_AFTER - 1))
echo "   une seule commande, stock décompté une fois ✓"
curl -sf "${AUTH[@]}" -X POST "$API/api/orders/$FIRST/cancel" > /dev/null

echo "🚫 Stock insuffisant : 422 attendu"
test "$(curl -s -o /dev/null -w '%{http_code}' "${AUTH[@]}" -X POST "$API/api/orders" \
  -d "{\"customerEmail\":\"client@exemple.ma\",\"items\":[{\"productId\":\"$PRODUCT\",\"quantity\":99999}]}")" = "422"

wait_notification() {
  for i in $(seq 1 40); do
    curl -sf "$HUB/notifications" | jq -e --arg t "$1" --arg r "$2" 'any(.[]; .type == $t and (.subject | contains($r)))' > /dev/null && return 0
    sleep 2
  done
  echo "❌ Notification $1 pour $2 non reçue"; exit 1
}
echo "📨 NotifyHub a-t-il reçu OrderPlaced via RabbitMQ ?"; wait_notification OrderPlaced "$REFERENCE"; echo "   ✓"

echo "↩️  Annulation"
curl -sf "${AUTH[@]}" -X POST "$API/api/orders/$ORDER_ID/cancel" > /dev/null
test "$(curl -sf "${AUTH[@]}" "$API/api/products/$PRODUCT" | jq .stockQuantity)" -eq "$STOCK_BEFORE" && echo "   stock restauré ✓"
wait_notification OrderCancelled "$REFERENCE"; echo "   OrderCancelled reçu ✓"

echo "🖥️  Back-office Blazor"
test "$(curl -s -o /dev/null -w '%{http_code}' "$WEB/account/login")" = "200"
curl -sf "$WEB/account/login" | grep -q "StockFlow" && echo "   page de connexion ✓"

echo "📈 Métriques Prometheus"
curl -sf "$API/metrics" | grep -q "^stockflow_orders_placed_total" && echo "   /metrics expose les compteurs métier ✓"
for i in $(seq 1 30); do
  curl -sf "$PROMETHEUS/api/v1/query?query=up%7Bjob%3D%22stockflow-api%22%7D" | jq -e '.data.result[0].value[1] == "1"' > /dev/null && break
  [ "$i" -eq 30 ] && { echo "❌ Prometheus ne collecte pas l'API"; exit 1; }; sleep 2
done
echo "   Prometheus collecte l'API ✓"
curl -sf "$GRAFANA/api/health" > /dev/null && echo "   Grafana répond ✓"

echo "🧵 Traces Jaeger : l'API et NotifyHub ont envoyé leurs spans"
for i in $(seq 1 30); do
  SERVICES=$(curl -sf "$JAEGER/api/services" || echo '{}')
  echo "$SERVICES" | jq -e '(.data // []) | (index("stockflow-api") != null) and (index("notifyhub") != null)' > /dev/null && break
  [ "$i" -eq 30 ] && { echo "❌ Traces absentes de Jaeger : $SERVICES"; exit 1; }; sleep 2
done
echo "   ✓"

echo "✅ Test de bout en bout réussi"
