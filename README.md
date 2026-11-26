# 📦 StockFlow & NotifyHub – Commandes, stocks et microservices en .NET 8

> **StockFlow** gère des produits, des stocks et des commandes. Il comprend une API REST **ASP.NET Core** en **Clean Architecture** et un **back-office Blazor**. Chaque commande publie un événement dans **RabbitMQ**, de façon fiable grâce à une **outbox transactionnelle**. **NotifyHub**, un second microservice, consomme ces événements pour notifier le client, avec **reprises automatiques** et persistance dans **SQL Server**.
> L'ensemble est **supervisé avec OpenTelemetry** : traces distribuées dans **Jaeger**, métriques dans **Prometheus**, tableau de bord **Grafana**.

![CI](https://github.com/mohammed-mrabet/stockflow/actions/workflows/ci.yml/badge.svg)

*Projet personnel réalisé pour apprendre l'écosystème C# / .NET, en m'appuyant sur ce que je pratique déjà en Java / Spring Boot : architecture en couches, ORM, JWT, tests, Docker.*

![Tableau de bord du back-office](docs/screenshots/01-tableau-de-bord.png)

## 🏗️ Architecture

```mermaid
flowchart LR
    User[Back-office<br/>Blazor Server] -->|HTTP + JWT| API
    Swagger[Client HTTP<br/>Swagger] -->|JWT| API
    subgraph StockFlow [StockFlow – Clean Architecture]
        API[StockFlow.Api<br/>Minimal API, JWT, Swagger] --> APP[StockFlow.Application<br/>cas d'usage, ports]
        APP --> DOM[StockFlow.Domain<br/>entités, règles métier]
        INF[StockFlow.Infrastructure<br/>EF Core, migrations, MassTransit] -.implémente.-> APP
    end
    INF --> PG[(PostgreSQL<br/>+ outbox + journal)]
    INF -->|OrderPlaced<br/>OrderCancelled<br/>LowStockDetected| MQ{{RabbitMQ}}
    MQ --> HUB[NotifyHub<br/>consommateurs MassTransit]
    HUB --> SQL[(SQL Server)]
    MQ -. après 3 reprises .-> ERR[[files _error]]
    User & API & HUB -. traces OTLP .-> J[Jaeger]
    P[Prometheus] -. /metrics .-> User & API & HUB
    G[Grafana] --> P
```

| Projet | Rôle | Dépendances |
|---|---|---|
| `StockFlow.Domain` | Entités `Product`, `Order`, `StockMovement` et règles métier | aucune |
| `StockFlow.Application` | Cas d'usage, recherche paginée, idempotence, **ports** (interfaces), traces et métriques métier | Domain, Contracts |
| `StockFlow.Infrastructure` | EF Core + PostgreSQL, **migrations versionnées**, repositories, outbox MassTransit | Application |
| `StockFlow.Api` | Endpoints REST, JWT, Swagger, erreurs ProblemDetails | Infrastructure, ServiceDefaults |
| `StockFlow.Web` | **Back-office Blazor Server**. Il passe uniquement par l'API (aucune référence au domaine ni à la base). | ServiceDefaults |
| `StockFlow.ServiceDefaults` | Configuration OpenTelemetry commune aux trois services (sur le modèle de .NET Aspire) | – |
| `StockFlow.Contracts` | Messages partagés entre les deux services | aucune |
| `NotifyHub` | Microservice consommateur : notifications, idempotence, SQL Server | Contracts, ServiceDefaults |

**La règle de dépendance** : le domaine ne dépend de rien. L'application définit des interfaces (`IOrderRepository`, `IEventPublisher`…) que l'infrastructure implémente. Toute la logique métier se teste donc sans base de données ni RabbitMQ.

## ✨ Points techniques

### Règles métier et cohérence
- **Règles dans le domaine** :
  - le stock n'est jamais négatif ;
  - une commande réserve **tout ou rien** ;
  - le prix est figé au moment de la commande ;
  - une annulation remet le stock une seule fois, et seulement si tous les produits existent encore.
- **Journal des mouvements de stock** :
  - chaque variation crée une ligne non modifiable : stock initial, réception (avec n° de bon de livraison), vente, annulation, correction d'inventaire (avec motif obligatoire) ;
  - chaque ligne garde le stock après le mouvement, la référence de la commande et **l'auteur**, tiré du jeton JWT ;
  - le stock d'un produit est toujours la somme de ses mouvements.
  - Les mouvements sont créés par le domaine, puis enregistrés par l'unité de travail **dans la même transaction** que le stock. Aucun service ne peut oublier de les écrire.
- **Commandes idempotentes** (en-tête `Idempotency-Key`) : si le client renvoie la même requête (double clic, coupure réseau, nouvel essai automatique), l'API renvoie la commande déjà créée (en-tête `Idempotent-Replayed: true`) au lieu de décompter le stock deux fois.
  - La clé est propre à chaque utilisateur.
  - Réutiliser une clé pour une autre commande donne `422`.
  - Deux requêtes identiques simultanées sont départagées par la clé primaire en base (`409`, puis rejeu).
- **Outbox transactionnelle (MassTransit + EF Core)** : l'événement `OrderPlaced` est enregistré dans la même transaction que la commande, puis envoyé à RabbitMQ. Il n'y a jamais de commande sans notification, ni l'inverse.
- **Concurrence optimiste** sur le stock (colonne `xmin` de PostgreSQL) : deux commandes simultanées ne peuvent pas vendre la même unité.

### API
- **Recherche et pagination côté serveur** :
  - produits : SKU ou nom, stock bas, 6 tris ;
  - commandes : référence ou e-mail, statut, période ;
  - journal : produit, type, référence.
  - Les réponses suivent le format `{ items, page, pageSize, totalCount, totalPages }`.
  - Les filtres sont écrits en LINQ pur : les tests unitaires les exécutent en mémoire, et EF Core les traduit en SQL (vérifié par les tests d'intégration).
- **Sécurité** : JWT, avec les rôles `Admin` (catalogue, réceptions, inventaires) et `Vendeur` (commandes).
- **Erreurs** au format **ProblemDetails** (RFC 7807) : 400, 404, 409, 422.

### Back-office Blazor
- Connexion à l'API : le jeton JWT est conservé dans le cookie chiffré du back-office et expire avec lui.
- Pages :
  - tableau de bord (valeur du stock, chiffre d'affaires sur 7 jours, produits à réapprovisionner) ;
  - catalogue avec recherche, tri et pagination ;
  - fiche produit avec réception, inventaire et historique ;
  - prise de commande sur plusieurs lignes ;
  - liste des commandes avec détail et annulation ;
  - journal des stocks ;
  - notifications NotifyHub.
- Le formulaire de commande envoie une **clé d'idempotence**. Si un conflit passager survient, il réessaie avec la même clé, donc jamais de doublon.

### Supervision (OpenTelemetry)
- **Traces distribuées** : une action du back-office se suit dans Jaeger, du clic jusqu'à NotifyHub :
  - back-office → API ;
  - API → requêtes SQL (Npgsql) ;
  - API → publication RabbitMQ ;
  - RabbitMQ → consommation par NotifyHub.
  - Le contexte W3C circule dans les en-têtes HTTP et dans les messages.
- **Métriques Prometheus** : HTTP (débit, latence p95, erreurs par code), MassTransit, et compteurs métier :
  - commandes enregistrées, refusées (par motif), annulées ;
  - panier moyen ;
  - requêtes rejouées ;
  - mouvements de stock par type ;
  - notifications envoyées, doublons, échecs.
- **Grafana** est provisionné automatiquement : source de données et tableau de bord « StockFlow — supervision ».
- Les journaux contiennent `TraceId` / `SpanId`, pour passer d'une ligne de log à la trace complète.

### NotifyHub
- **Reprises** : 3 nouvelles tentatives (après 1 s, 5 s puis 15 s), puis le message va dans la file `…_error` au lieu d'être perdu.
- **Idempotence** : un message reçu deux fois (cas normal avec RabbitMQ) ne crée qu'une notification, grâce à un index unique sur `MessageId`.

## 🚀 Lancer le projet

```bash
git clone https://github.com/mohammed-mrabet/stockflow.git
cd stockflow
docker compose up --build
```

| Service | Adresse |
|---|---|
| **Back-office Blazor** | http://localhost:5002 (`admin` / `admin123` ou `vendeur` / `vendeur123`) |
| StockFlow API (Swagger) | http://localhost:5000 |
| NotifyHub (notifications reçues) | http://localhost:5001/notifications |
| Grafana (tableau de bord) | http://localhost:3000 |
| Jaeger (traces) | http://localhost:16686 |
| Prometheus | http://localhost:9090 |
| Console RabbitMQ | http://localhost:15672 (guest / guest) |

Le schéma de la base est créé par les **migrations EF Core** au démarrage de l'API. Un catalogue de démonstration de 8 produits est ensuite ajouté. SQL Server met environ 20 secondes à démarrer : NotifyHub réessaie automatiquement de s'y connecter.

> Si vous aviez lancé une version précédente (schéma créé par `EnsureCreated`), supprimez d'abord l'ancien volume : `docker compose down -v`.

**Essai rapide**
1. Ouvrir le back-office, se connecter en `vendeur` et passer une commande.
2. Dans **Notifications**, la confirmation arrive via RabbitMQ et NotifyHub.
3. Dans Jaeger, choisir le service `stockflow-web` : la trace montre la commande de bout en bout.
4. Dans Grafana, le tableau de bord se met à jour toutes les 10 secondes.

<details>
<summary>📸 Autres captures du back-office</summary>

| | |
|---|---|
| ![Produits](docs/screenshots/02-produits.png) | ![Fiche produit](docs/screenshots/03-fiche-produit.png) |
| ![Journal des stocks](docs/screenshots/04-journal-des-stocks.png) | ![Nouvelle commande](docs/screenshots/05-nouvelle-commande.png) |
| ![Commandes](docs/screenshots/06-commandes.png) | ![Notifications](docs/screenshots/07-notifications.png) |

*Captures du vrai back-office et des vrais endpoints de l'API. Pour les produire, les dépôts EF Core étaient remplacés par les implémentations en mémoire des tests, avec des données de démonstration fictives.*
</details>

## 🗄️ Migrations EF Core

Le schéma est versionné dans `src/StockFlow.Infrastructure/Persistence/Migrations` :
- `InitialCreate` : catalogue, commandes, tables de l'outbox MassTransit ;
- `StockLedgerAndIdempotency` : journal des mouvements et clés d'idempotence, avec reprise du stock existant.

```bash
dotnet tool restore
dotnet ef migrations add NomDeLaMigration --project src/StockFlow.Infrastructure --output-dir Persistence/Migrations
```

Un test d'intégration vérifie que les migrations correspondent exactement au modèle EF Core. Il fait le même contrôle que `has-pending-model-changes` et liste les différences s'il y en a.

## 🧪 Tests

| Niveau | Commande | Contenu |
|---|---|---|
| **Unitaires** (39) | `dotnet test tests/StockFlow.UnitTests` | Domaine : stock, tout-ou-rien, journal, inventaire. Cas d'usage avec les ports en mémoire : idempotence, recherche, pagination, tableau de bord. |
| **Intégration** | `dotnet test tests/StockFlow.IntegrationTests` (Docker requis) | Vraie API avec PostgreSQL 16 et RabbitMQ 3.13 démarrés par **Testcontainers** (voir ci-dessous). |
| **Bout en bout** | `docker compose up -d --build && bash scripts/e2e.sh` | Toute la stack Docker Compose (voir ci-dessous). |

**Tests d'intégration :**
- migrations appliquées et conformes au modèle ;
- 8 commandes simultanées sur la dernière unité : une seule réussit ;
- idempotence, y compris avec des requêtes simultanées ;
- journal avec ses auteurs ;
- recherche traduite en SQL ;
- événement publié dans RabbitMQ via l'outbox.

**Test de bout en bout :**
- rôles (401/403), commande, stock et journal ;
- idempotence, refus pour stock insuffisant (422) ;
- notifications reçues par NotifyHub, annulation ;
- back-office, métriques collectées par Prometheus, traces présentes dans Jaeger.

La **CI GitHub Actions** exécute les trois niveaux dans des jobs séparés.

## 🛠️ Stack technique

- **Langage et framework** : C# 12, **.NET 8**, **ASP.NET Core** (Minimal API), **Blazor Server**.
- **Données** : **Entity Framework Core 8** avec migrations, **PostgreSQL**, **SQL Server**.
- **Messagerie** : **RabbitMQ**, **MassTransit 8** (outbox).
- **Sécurité et API** : **JWT**, **Swagger / OpenAPI**.
- **Supervision** : **OpenTelemetry**, **Jaeger**, **Prometheus**, **Grafana**.
- **Tests** : **xUnit**, **Testcontainers**.
- **Livraison** : **Docker Compose**, **GitHub Actions**.

## 🗺️ Pistes d'amélioration

- Envoi réel des e-mails (SMTP) et modèles HTML
- Purge planifiée des clés d'idempotence anciennes (elles sont horodatées et indexées pour cela)
- Exports CSV du journal des stocks
- Utilisateurs en base (mots de passe hachés) ou fournisseur d'identité, à la place des comptes de démonstration

## 🤖 Méthode de travail

J'ai conçu et fait évoluer ce projet avec l'aide d'un assistant IA (Claude) : architecture, écriture du code, tests et documentation. J'ai relu le code et je suis capable d'expliquer chaque choix technique.

## 👤 Auteur

**Mohammed MRABET** – Master Ingénierie Informatique, Faculté des Sciences d'Oujda
[LinkedIn](https://www.linkedin.com/in/mohammed-mrabet-b3021b410/) · [GitHub](https://github.com/mohammed-mrabet)
