# EEG Telemetry Hub

An educational web app for fictional EEG acquisition-device telemetry. It is not a medical device or diagnostic tool. Do not use real patient data.

## Current phase

The app includes an ASP.NET Core Minimal API, an auto-polling dashboard, a core class library, an xUnit test project, a health endpoint, and a GitHub Actions build/test/deployment workflow. It is packaged as one .NET 10 Linux container for the existing Azure Container App `wp1-s09-api`; the dashboard and API are served by that same container. The Core library defines mock device and telemetry models, validates telemetry fields, and evaluates operational thresholds configured in `src/EegTelemetryHub.Api/appsettings.json`. Device profiles and telemetry are persisted using Azure Table Storage. API operations emit structured logs for accepted/rejected telemetry, device profile changes, and Azure Table Storage failures.

## Requirements

- .NET 10 SDK

## Build and test

Run these commands from the solution directory:

```powershell
dotnet restore EegTelemetryHub.sln
dotnet build EegTelemetryHub.sln --configuration Release
dotnet test EegTelemetryHub.sln --configuration Release
```

## Run locally

From the solution directory:

```powershell
dotnet run --project src\EegTelemetryHub.Api -- --urls http://localhost:5000
```

Open `http://localhost:5000` for the dashboard and `http://localhost:5000/health` for the health response. The dashboard can create, edit, and delete device profiles, start or stop a fictional telemetry stream, and display recent readings and operational alerts. It polls the API every five seconds. Use mock values only.

The UI uses text-only DOM rendering for API-provided values. If an API request fails, it displays the API error or a network message rather than silently showing success.

## Azure Container Apps and Table Storage

The API uses the official Azure Tables SDK and `DefaultAzureCredential`. It does not use a connection string or store credentials in source. In Azure, configure `Storage__TableServiceUri` on the Container App with the HTTPS table-service endpoint for the assigned storage account. The application reads this environment variable as `Storage:TableServiceUri`.

```powershell
$env:Storage__TableServiceUri = 'https://<your-storage-account>.table.core.windows.net'
dotnet run --project src\EegTelemetryHub.Api -- --urls http://localhost:5000
```

The storage account must contain the tables named by `Storage:DevicesTableName` and `Storage:TelemetryTableName` in `src/EegTelemetryHub.Api/appsettings.json` (`EegDevices` and `EegTelemetry` by default). The application does not create tables. Assign the Container App's user-assigned managed identity the **Storage Table Data Contributor** role on the storage account or tables. The workflow sets `AZURE_CLIENT_ID` to the configured runtime identity client ID so `DefaultAzureCredential` selects that identity. The health endpoint and dashboard shell do not require a storage connection, but API data operations do.

For local development, `DefaultAzureCredential` uses your local developer identity, which must have the same table data role. Never place credentials or real telemetry in this repository.

## API routes

- `GET /api/devices` and `GET /api/devices/{deviceId}` read device profiles.
- `POST /api/devices`, `PUT /api/devices/{deviceId}`, and `DELETE /api/devices/{deviceId}` provide profile CRUD.
- `POST /api/devices/{deviceId}/telemetry` validates and stores one mock reading.
- `GET /api/devices/{deviceId}/telemetry?limit=50` returns up to 100 readings from the most recent 24 hours.
- `GET /api/devices/{deviceId}/status` returns the newest reading and its operational alert assessment, or null values when the device has no recent readings.

Telemetry is partitioned by device and UTC day. Reverse-time row keys make newer records sort first within each partition. Device profiles can be deleted independently; their telemetry records remain in storage.

The automated API integration tests replace the Azure repositories with fakes, so builds and tests do not require Azure credentials or make cloud requests.

## Application logging

The API uses structured `ILogger` logs with Information entries for accepted telemetry and device profile changes, Warning entries for invalid or unavailable-device telemetry, and Error entries for Azure Table Storage failures on telemetry routes. Log fields provide operational context such as device ID and accepted packet count; telemetry readings and complete request payloads are not logged. Storage exceptions are rethrown after logging so failed requests remain failures instead of appearing successful. The default ASP.NET Core console provider writes to the Container App log stream.

## CI

The repository-root `.github/workflows/deploy.yml` runs restore, build, and tests for pushes and pull requests that change `EegTelemetryHub/**` or the workflow. After those checks pass, a push to the default branch builds and pushes an immutable image to the existing Azure Container Registry, updates only `wp1-s09-api`, waits for the new revision, and smoke-tests `/health` and the dashboard. Pull requests never authenticate to Azure or deploy. `workflow_dispatch` is also available on the default branch.

### Azure deployment prerequisites

The workflow uses Azure federated identity credentials through GitHub Actions OIDC; it does not use a publish profile or store an Azure password. Configure these **repository variables** (identifiers and service endpoints, not secret values):

- `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID`: identifiers for the deployment identity and subscription used by the GitHub OIDC login.
- `RESOURCE_GROUP`: resource group containing the target Container App.
- `API_APP`: set to `wp1-s09-api`.
- `ACR_NAME` and `ACR_SERVER`: name and login server of the existing Azure Container Registry.
- `RUNTIME_CLIENT_ID`: client ID of the user-assigned identity attached to `wp1-s09-api` and authorized for Table Storage. This is distinct from the deployment identity.
- `TABLE_SERVICE_URI`: HTTPS Table service endpoint for the assigned storage account.

The deployment identity needs a GitHub federated credential for this repository's default branch, permission to push to the registry, and permission to update/read the target Container App. The workflow publishes to the ACR repository `wp1/s09/eeg-telemetryhub`; on an ABAC-enabled registry, the deployment identity's repository-writer condition must allow that path. The existing Container App must already have external ingress targeting port 8080 and be configured to pull from that registry. Its runtime identity must be attached to the app and have the Table Storage data role described above. No GitHub secrets are required for OIDC authentication. Ask the instructor or resource administrator to confirm these assignments if the workflow reports an authorization error.

The workflow does not create Azure resources, configure GitHub variables or federated credentials, sign in interactively, or deploy from this local change. Once the workflow is pushed and merged to the default branch, successful checks trigger deployment. Verify the app URL and Container App logs in Azure after that workflow run.
