#!/usr/bin/env bash
# Test de bout en bout : API -> PostgreSQL -> outbox -> RabbitMQ -> NotifyHub -> SQL Server.
# Prérequis : la stack Docker Compose est démarrée.
set -euo pipefail
API=${API:-http://localhost:5000}
HUB=${HUB:-http://localhost:5001}

wait_for() {
  for i in $(seq 1 60); do curl -sf "$1" > /dev/null && return 0; sleep 3; done
  echo "❌ $1 ne répond pas"; exit 1
}
echo "⏳ Attente des services…"; wait_for "$API/health"; wait_for "$HUB/health"

echo "🔑 Authentification"
TOKEN=$(curl -sf -X POST "$API/api/auth/token" -H "Content-Type: application/json" \
  -d '{"username":"vendeur","password":"vendeur123"}' | jq -r .accessToken)
AUTH=(-H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json")

echo "🔒 Sans jeton : 401 attendu"
test "$(curl -s -o /dev/null -w '%{http_code}' "$API/api/products")" = "401"

echo "🔒 Un vendeur ne peut pas créer de produit : 403 attendu"
test "$(curl -s -o /dev/null -w '%{http_code}' "${AUTH[@]}" -X POST "$API/api/products" \
  -d '{"sku":"X1","name":"Test","unitPrice":10,"stockQuantity":1}')" = "403"

PRODUCT=$(curl -sf "${AUTH[@]}" "$API/api/products" | jq -r '.[] | select(.sku=="CLV-001") | .id')
STOCK_BEFORE=$(curl -sf "${AUTH[@]}" "$API/api/products/$PRODUCT" | jq .stockQuantity)

echo "🛒 Commande de 2 claviers"
ORDER=$(curl -sf "${AUTH[@]}" -X POST "$API/api/orders" \
  -d "{\"customerEmail\":\"client@exemple.ma\",\"items\":[{\"productId\":\"$PRODUCT\",\"quantity\":2}]}")
ORDER_ID=$(echo "$ORDER" | jq -r .id); REFERENCE=$(echo "$ORDER" | jq -r .reference)
STOCK_AFTER=$(curl -sf "${AUTH[@]}" "$API/api/products/$PRODUCT" | jq .stockQuantity)
test "$STOCK_AFTER" -eq $((STOCK_BEFORE - 2)) && echo "   stock : $STOCK_BEFORE -> $STOCK_AFTER ✓"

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

echo "✅ Test de bout en bout réussi"
