# 📦 StockFlow & NotifyHub – Commandes, stocks et microservices en .NET 8

> **StockFlow** est une API REST de gestion des produits, des stocks et des commandes, en **ASP.NET Core** selon une **Clean Architecture**. À chaque commande, elle publie un événement dans **RabbitMQ**. **NotifyHub**, un second microservice, le consomme pour notifier le client, avec **reprises automatiques** en cas d'erreur et persistance dans **SQL Server**.

![CI](https://github.com/mohammed-mrabet/stockflow/actions/workflows/ci.yml/badge.svg)

*Projet personnel réalisé pour apprendre l'écosystème C# / .NET, en m'appuyant sur ce que je pratique déjà en Java / Spring Boot (architecture en couches, ORM, JWT, tests, Docker).*

## 🏗️ Architecture

```mermaid
flowchart LR
    Client[Client HTTP<br/>Swagger] -->|JWT| API
    subgraph StockFlow [StockFlow – Clean Architecture]
        API[StockFlow.Api<br/>Minimal API, JWT, Swagger] --> APP[StockFlow.Application<br/>cas d'usage, ports]
        APP --> DOM[StockFlow.Domain<br/>entités, règles métier]
        INF[StockFlow.Infrastructure<br/>EF Core, MassTransit] -.implémente.-> APP
    end
    INF --> PG[(PostgreSQL<br/>+ outbox)]
    INF -->|OrderPlaced<br/>OrderCancelled<br/>LowStockDetected| MQ{{RabbitMQ}}
    MQ --> HUB[NotifyHub<br/>consommateurs MassTransit]
    HUB --> SQL[(SQL Server)]
    MQ -. après 3 reprises .-> ERR[[files _error]]
```

| Projet | Rôle | Dépendances |
|---|---|---|
| `StockFlow.Domain` | Entités `Product`, `Order`, `OrderLine` et règles métier | aucune |
| `StockFlow.Application` | Cas d'usage (`OrderService`, `ProductService`), validation, **ports** (interfaces) | Domain, Contracts |
| `StockFlow.Infrastructure` | EF Core + PostgreSQL, repositories, publication MassTransit avec outbox | Application |
| `StockFlow.Api` | Endpoints REST, JWT, Swagger, gestion des erreurs (ProblemDetails) | Infrastructure |
| `StockFlow.Contracts` | Messages partagés entre les deux services | aucune |
| `NotifyHub` | Microservice consommateur : notifications, idempotence, SQL Server | Contracts |

**La règle de dépendance** : le domaine ne dépend de rien. L'application définit des interfaces (`IOrderRepository`, `IEventPublisher`…) que l'infrastructure implémente. On peut donc tester toute la logique métier sans base de données ni RabbitMQ.

## ✨ Points techniques

- **Règles métier dans le domaine** : stock jamais négatif ; une commande réserve **tout ou rien** (si une ligne manque de stock, aucune n'est réservée) ; prix figé au moment de la commande ; l'annulation remet le stock une seule fois.
- **Outbox transactionnelle (MassTransit + EF Core)** : l'événement `OrderPlaced` est enregistré **dans la même transaction** que la commande, puis envoyé à RabbitMQ. Si la base échoue, aucun message ne part ; si RabbitMQ est indisponible, le message part plus tard. Pas de commande sans notification, ni l'inverse.
- **Concurrence optimiste** sur le stock (colonne `xmin` de PostgreSQL) : deux commandes simultanées ne peuvent pas vendre la même unité. La seconde reçoit un `409 Conflict`.
- **Reprises et file d'erreur** : NotifyHub réessaie 3 fois (après 1 s, 5 s puis 15 s). Après le 3ᵉ échec, MassTransit place le message dans la file `…_error`, consultable dans la console RabbitMQ, au lieu de le perdre. *Démonstration : commander avec une adresse en `@invalid.test`.*
- **Idempotence** : un message reçu deux fois (cas normal avec RabbitMQ) ne crée qu'une notification, grâce à un index unique sur `MessageId`.
- **Alerte de stock bas** : un événement `LowStockDetected` est publié quand un produit passe sous son seuil de réapprovisionnement.
- **Sécurité** : authentification **JWT**, rôles `Admin` (catalogue, stocks) et `Vendeur` (commandes).
- **Erreurs homogènes** au format **ProblemDetails** (RFC 7807) : 400 validation, 404, 409 conflit, 422 règle métier (avec le SKU et le stock disponible).

## 🚀 Lancer le projet

```bash
git clone https://github.com/mohammed-mrabet/stockflow.git
cd stockflow
docker compose up --build
```

| Service | Adresse |
|---|---|
| StockFlow API (Swagger) | http://localhost:5000 |
| NotifyHub (notifications reçues) | http://localhost:5001/notifications |
| Console RabbitMQ | http://localhost:15672 (guest / guest) |

**Essai dans Swagger**
1. `POST /api/auth/token` avec `{"username": "vendeur", "password": "vendeur123"}` (ou `admin` / `admin123`).
2. Cliquer sur **Authorize** et coller le jeton.
3. `GET /api/products`, puis `POST /api/orders` avec l'`id` d'un produit.
4. Ouvrir http://localhost:5001/notifications : la confirmation de commande est arrivée via RabbitMQ.

Un catalogue de démonstration (5 produits) est créé au premier démarrage. SQL Server met environ 20 secondes à démarrer : NotifyHub réessaie automatiquement de s'y connecter.

## 🧪 Tests

```bash
dotnet test
```
**17 tests unitaires xUnit** : règles du domaine (stock, tout-ou-rien, prix figé, annulation) et cas d'usage de l'application avec des implémentations en mémoire des ports (aucune base, aucun broker).

```bash
docker compose up -d --build && bash scripts/e2e.sh
```
**Test de bout en bout** : authentification, contrôle des rôles (401/403), commande, mise à jour du stock, refus pour stock insuffisant (422), réception de la notification par NotifyHub via RabbitMQ, annulation et restauration du stock.

La **CI GitHub Actions** exécute les deux : build et tests unitaires, puis démarrage de toute la stack Docker Compose et test de bout en bout.

## 🛠️ Stack technique

C# 12, **.NET 8**, **ASP.NET Core** (Minimal API), **Entity Framework Core 8**, **PostgreSQL**, **SQL Server**, **RabbitMQ**, **MassTransit 8**, **JWT**, **Swagger / OpenAPI**, **xUnit**, **Docker Compose**, **GitHub Actions**.

## 🗺️ Pistes d'amélioration

- Migrations EF Core versionnées (au lieu de `EnsureCreated`)
- Tests d'intégration avec Testcontainers (vrais PostgreSQL et RabbitMQ)
- Envoi réel des e-mails (SMTP) et modèles HTML
- Traçage distribué OpenTelemetry entre les deux services

## 👤 Auteur

**Mohammed MRABET** – Master Ingénierie Informatique, Faculté des Sciences d'Oujda
[LinkedIn](https://www.linkedin.com/in/mohammed-mrabet-b3021b410/) · [GitHub](https://github.com/mohammed-mrabet)
