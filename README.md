# wp1-fall26-azure

## Student project deployment: EEG Telemetry Hub

The `EegTelemetryHub` folder contains the educational EEG telemetry app. Its GitHub Actions workflow builds and tests that solution on pushes and pull requests, then deploys it to the existing `wp1-s09-api` Container App after successful checks on the repository's default branch. The app serves both its dashboard and API from one container; the workflow does not deploy the class frontend.

**Deployment impact:** this replaces the class API running in `wp1-s09-api`, so the existing class frontend may no longer work with that API. The workflow updates the app image and only the EEG storage/identity environment variables; it does not replace the Container App's ingress, identity, registry, scaling, or other configuration.

See [`EegTelemetryHub/README.md`](./EegTelemetryHub/README.md) for local setup, storage requirements, deployment variables, and verification steps.

## Service status demo

This repository contains two .NET 10 applications:

- `frontend` serves the status page on port 8080. Its `/api/health` route forwards requests to the API.
- `api` exposes `/health` and creates/retrieves PostgreSQL-backed service records at `/api/services`.

The frontend uses `ApiBaseUrl`. GitHub Actions deploys the API first and then configures the frontend to use its HTTPS URL.

## Run locally with Docker Compose

From the repository root, start Docker Desktop and run:

```powershell
docker compose up --build
```

The API is available at <http://localhost:8080/health>. PostgreSQL 17 is available on port 5432; Compose waits for its health check and stores data in the `pgdata` named volume. `POST /api/services` creates a record and returns `201 Created`. Set `POSTGRES_PASSWORD` to override the local development password.

Stop with `Ctrl+C`, then run `docker compose down`. The named volume is retained; `docker compose down --volumes` deletes the local database data.

## Azure PostgreSQL deployment

The API uses the assigned user-managed identity to acquire a Microsoft Entra access token for Azure Database for PostgreSQL. The connection uses TLS certificate and hostname verification (`VerifyFull`); no database password or connection string is deployed. The API uses the local password-based connection only when running without a managed identity configuration.

Configure these non-secret GitHub Actions variables for the assigned student resources:

- `POSTGRES_SERVER`: PostgreSQL server hostname only, such as `psql-mstc-shared.postgres.database.azure.com`
- `POSTGRES_DATABASE`: the assigned database name
- `POSTGRES_USERNAME`: the PostgreSQL Entra role granted to the API identity
- `RUNTIME_IDENTITY_ID` and `RUNTIME_CLIENT_ID`: resource ID and client ID of the assigned user-managed identity
- The existing deployment variables for the subscription, resource group, Container Apps environment, registry, and app names

Assign that same user-managed identity to the API Container App. A PostgreSQL administrator must enable Entra authentication, map the identity to the role configured as `POSTGRES_USERNAME`, and run [`api/sql/postgres-service-records.sql`](./api/sql/postgres-service-records.sql) against the assigned database. The script creates the table and grants the API role only the access needed to read and insert service records. Do not configure a database password as an app setting.

## Scoped logical backup and isolated restore

Run these commands from PowerShell in a directory where you want to keep `student_db.dump`. Use the host, database, and username assigned for your account; `-W` prompts for the PostgreSQL tool credential rather than putting it in the command:

```powershell
pg_dump -h psql-mstc-shared.postgres.database.azure.com `
  -U cdev_f26_sNN_app `
  -d cdev_f26_sNN `
  -Fc -O -x -v -W -f student_db.dump
```

Restore only to your own isolated test database, never another student's database:

```powershell
pg_restore -h psql-mstc-shared.postgres.database.azure.com `
  -U cdev_f26_sNN_app `
  -d cdev_f26_sNN_restore_test `
  -c --if-exists -O -x -1 -v -W student_db.dump
```

PostgreSQL cannot query a table in a different database using `other_database.service_records` in a `UNION`; each query must connect to its own database. Compare row counts and checksums by running this query once against the live database and once against the restore database, then confirm both results match:

```sql
SELECT COUNT(*) AS total_rows,
       md5(COALESCE(string_agg(id::text || service_name, ',' ORDER BY id), '')) AS data_checksum
FROM service_records;
```

For example, set `-d cdev_f26_sNN` for the first `psql` call and `-d cdev_f26_sNN_restore_test` for the second. Both connections must use the same assigned server and role. Keep the dump scoped to your assigned database and do not restore outside your isolated test target.
