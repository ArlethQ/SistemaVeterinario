# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

Veterinary hospital management system (clinical records, admission, hospitalization/kardex, surgery, pharmacy/inventory, diagnostics, agenda) plus integrated Ecuadorian electronic invoicing (SRI) and accounting ("EContax"). It is a migration of a legacy ASP.NET WebForms system to Blazor Server, sharing the same SQL Server database. Code, identifiers, comments, UI text and docs are in **Spanish** — keep new code consistent with that.

## Commands

```powershell
dotnet build SistemaVeterinario.slnx          # builds web app + invoicing module
dotnet run --project HosvetKardex.Web.csproj   # http://localhost:5041 (https://localhost:7214 with --launch-profile https)

# One-off provisioning of a superadmin account (needs VeterinariaConnection configured)
dotnet run --project HosvetKardex.Web.csproj --no-launch-profile -- --aprovisionar-superadministrador <correo> "<nombre completo>"
```

There is no test project. Verification is done by running the app against a real database.

## Configuration

- Secrets are never committed. Local values go in `appsettings.Local.json` (git-ignored, loaded by `Program.cs`, excluded from publish), env vars, or user secrets. See `docs/seguridad-configuracion-externa.md` for the expected keys (`ConnectionStrings__VeterinariaConnection`, SMTP/GraphMail, `FirmaClinica__*`, etc.).
- `VeterinariaConnection` is the single database; `Program.cs` also copies it into `ConnectionStrings:DefaultConnection` for the invoicing module's EF `AppDbContext`.
- `Program.cs` may pull API keys from sibling repos (`../API.Firma`, `../E-FACT/Simetric`) during development when not configured.
- Publish has MSBuild guards (`HosvetKardex.Web.csproj`) that fail if the output folder contains clinical signatures (`App_Data/FirmasClinicas`) or `appsettings*.Local.json`. Don't weaken these.

## Architecture

**Two projects, one app** (`SistemaVeterinario.slnx`):
- `HosvetKardex.Web.csproj` — the Blazor Server (Interactive Server render mode) host, .NET 9. Clinical pages live in `Components/Pages`, business logic in `Services/`, DTOs in `Models/`.
- `Modules/FacturacionNumerica/Simetric.csproj` — invoicing/accounting code ported from the external "Numérica/E-FACT" product (namespace `Simetric.*`). It is referenced as a project and its folder is excluded from the main project's compilation (`DefaultItemExcludes`). Its controllers are added via `AddApplicationPart`; `ControladoresHeredadosExcluidos` filters out legacy controllers that must not be exposed. Visible invoicing pages (`FacturacionNumerica.razor`, `*Numerica.razor`, `Components/Pages/Contabilidad`) are in the main project. See `Modules/FacturacionNumerica/README.md` for what is in/out of scope.

**Data access** — two styles coexist:
- Clinical side: raw SQL with Dapper through `ISqlDataService` (`Data/SqlDataService.cs`). Services take `ISqlDataService` and write SQL strings directly against legacy tables (`vt_*`, `hvt_*`, `qvt_*`, …). `SqlDataService` also performs idempotent schema compatibility patches on first connection.
- Invoicing/accounting side: EF Core `IDbContextFactory<AppDbContext>` from the Simetric module.
- Schema changes are hand-written idempotent SQL scripts (`IF OBJECT_ID ... IS NULL`, `COL_LENGTH ... IS NULL`) in `Data/Migrations/` (dated `yyyyMMdd_Nombre.sql`), `scripts/sql/` (numbered), and `Database/`. They are applied manually to the database; there are no EF migrations for the clinical schema. Some columns are also ensured at startup in `Program.cs`.

**Multi-tenancy** — data is scoped per company (`idEmpresa`) and location (`Localidad`). Use helpers in `Services/AlcanceEmpresaClinica.cs` (e.g. `FiltroCatalogo`, `PuedeConsultarPacienteAsync`) for scoping; catalog rows with `idEmpresa IS NULL` are shared/historical (`EmpresaHistorica = 1_000_001`). Invoicing has its own scoping (`AlcanceFacturacionVeterinaria`, `AlcanceApiFacturacionFilter`, `EmpresaVeterinariaActual`).

**Auth & permissions** — custom, not ASP.NET Identity:
- `SessionStateService` (in `Services/AuthService.cs`) is the scoped per-circuit session (user, role, empresa, localidad, superadmin flag); `VeterinariaAuthenticationStateProvider` exposes it to Blazor. Legacy passwords are SHA-1; superadmins use PBKDF2.
- `Components/AuthorizedRouteView.razor` gates every route: it checks the session and the role's menu permissions, then cascades a `PermisosNavegacion` object. Page access is derived from DB menu URLs (`PermisosNavegacion`), including `DependenciasPorVista`, which grants access to related views reachable from an allowed one — update it when adding a page reachable only through another page.
- Superadmins with `Localidad == 0` get `SuperadministracionLayout`; others get `MainLayout`.
- Internal HTTP calls from Blazor to the app's own API controllers go through an `HttpClient` with `InternalApiHeaderHandler`/`InternalApiAuthenticationHandler`.
- Mobile app endpoints are in `Controller/Movil*Controller.cs` under `/api/movil` (HTTPS redirect skipped in Development).

**Private files** — clinical signatures/certificates (`App_Data/FirmasClinicas`, DPAPI-protected keys), private documents (`App_Data/DocumentosPrivados`, served via `DocumentosPrivadosMiddleware`), and patient photos (served only via `/pacientes-fotos/{nhcl}` with a signed token) must never be exposed as static files. Generated documents under several `wwwroot/*` folders are excluded from the build content.

**Background workers** (`AddHostedService` in `Program.cs`): appointment/reminder emails, hospitalization reservation release, subscription emails/back-office, transfer reconciliation.

**AI assistant** — `Services/AsistenteIa/` (OpenAI client, tools, knowledge catalog) with UI widget `Components/Shared/AsistenteIaWidget.razor`; design in `docs/PLAN_ASISTENTE_IA.md`, DB in `scripts/sql/010-asistente-ia.sql`.

DI uses `ValidateScopes`/`ValidateOnBuild`, so every new service must be registered in `Program.cs` with a lifetime compatible with its dependencies.

## Docs

- `docs/matriz-migracion-webforms-blazor.md` — WebForms→Blazor migration status and known functional gaps.
- `docs/seguridad-configuracion-externa.md` — configuration keys, signature storage, publishing (Plesk/FileZilla) and auth rules.
