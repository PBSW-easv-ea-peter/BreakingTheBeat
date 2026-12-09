# Gateway API Endpoints

All endpoints are defined as controllers in `Controllers/`. Routes using `[controller]` resolve to the controller name without the `Controller` suffix (ASP.NET Core routing is case-insensitive, e.g. `/api/Release` = `/api/release`).

**Auth legend**

- **Public**: no authentication required
- **Authenticated**: any valid Bearer JWT
- **Roles**: Bearer JWT with one of the listed roles
- **Worker key**: anonymous, but requires the `X-Worker-Key` header (used by the OutboxWorker)

---

## User Management

### Auth: `AuthController`

| Method | Route | Body | Auth | Description |
|---|---|---|---|---|
| POST | `/api/Auth/register` | `RegisterUserRequest` | Roles: Admin | Register a new user |
| POST | `/api/Auth/login` | `LoginUserRequest` | Public | Log in and receive a token |

### Users: `UserController`

All require role **Admin**.

| Method | Route | Body | Description |
|---|---|---|---|
| GET | `/api/users` | — | List all users |
| PUT | `/api/users/{id:guid}` | `UpdateUserRequest` | Update a user |
| POST | `/api/users/{id:guid}/reset-password` | `ResetPasswordRequest` | Reset a user's password |
| DELETE | `/api/users/{id:guid}` | — | Delete a user |

### Roles: `RoleController`

| Method | Route | Auth | Description |
|---|---|---|---|
| GET | `/api/Role` | Roles: Admin | List all roles |

---

## Music Catalog

Role abbreviations: **A** = Admin, **CC** = Content creator, **QC** = Quality controller.

### Releases: `ReleaseController`

| Method | Route | Body | Auth | Description |
|---|---|---|---|---|
| POST | `/api/Release` | `CreateReleaseRequest` | A, CC | Create a release |
| GET | `/api/Release` | — | A, CC, QC | List all releases |
| GET | `/api/Release/{id:guid}` | — | A, CC, QC | Get release details |
| PUT | `/api/Release/{id:guid}` | `UpdateReleaseRequest` | A, CC | Update a release |
| DELETE | `/api/Release/{id:guid}` | — | A, CC | Delete a release |
| POST | `/api/Release/{id:guid}/withdraw` | — | A, CC | Withdraw a release |

### Tracks: `TrackController`

| Method | Route | Body | Auth | Description |
|---|---|---|---|---|
| POST | `/api/Track` | `TrackRequest` | A, CC | Create a track |
| GET | `/api/Track` | — | A, CC, QC | List all tracks |
| GET | `/api/Track/{id:guid}` | — | A, CC, QC | Get track details |
| PUT | `/api/Track/{id:guid}` | `UpdateTrackRequest` | A, CC | Update a track |
| DELETE | `/api/Track/{id:guid}` | — | A, CC | Delete a track |

### Contributors: `ContributorController`

| Method | Route | Body | Auth | Description |
|---|---|---|---|---|
| POST | `/api/Contributor` | `ContributorRequest` | A, CC | Create a contributor |
| GET | `/api/Contributor` | — | A, CC, QC | List all contributors |
| GET | `/api/Contributor/{id:guid}` | — | A, CC, QC | Get contributor details |
| DELETE | `/api/Contributor/{id:guid}` | — | A, CC | Delete a contributor |

### Labels: `LabelController`

| Method | Route | Body | Auth | Description |
|---|---|---|---|---|
| POST | `/api/Label` | `CreateLabelRequest` | A, CC | Create a label (returns `Guid`) |
| GET | `/api/Label` | — | A, CC, QC | List all labels |

### Lookup data

| Method | Route | Auth | Controller | Description |
|---|---|---|---|---|
| GET | `/api/ContributorRole` | A, CC, QC | `ContributorRoleController` | List contributor roles |
| GET | `/api/Country` | A, CC, QC | `CountryController` | List countries |
| GET | `/api/Genre` | A, CC, QC | `GenreController` | List genres |
| GET | `/api/Language` | A, CC, QC | `LanguageController` | List languages |

---

## Music Quality Control

### QC Releases: `QcReleaseController`

| Method | Route | Body | Auth | Description |
|---|---|---|---|---|
| POST | `/api/qc/releases` | `ReleaseSubmittedToQcDto` | Worker key | Receive a release submitted to QC |
| GET | `/api/qc/releases` | — | Roles: Admin, Quality controller | Get the QC queue |
| DELETE | `/api/qc/releases/{releaseId:guid}` | — | Worker key | Withdraw a release from QC |

---

## Podcast Catalog

### Podcasts: `PodcastController`

All require **Authenticated** (no role restriction).

| Method | Route | Body | Description |
|---|---|---|---|
| POST | `/api/podcasts/Podcast` | `NewPodcastRequest` | Create a podcast |
| GET | `/api/podcasts/Podcast` | — | List all podcasts |
| GET | `/api/podcasts/Podcast/{id}` | — | Get podcast details |
| PUT | `/api/podcasts/Podcast/{id}` | `PodcastUpdateRequest` | Update a podcast |
| DELETE | `/api/podcasts/Podcast/{id}` | — | Delete a podcast |
| POST | `/api/podcasts/Podcast/{podcastId:guid}/seasons` | `CreatePodcastSeasonRequest` | Create a season |
| DELETE | `/api/podcasts/Podcast/seasons/{seasonId:guid}` | — | Delete a season |
| POST | `/api/podcasts/Podcast/seasons/{seasonId:guid}/episodes` | `CreatePodcastEpisodeRequest` | Create an episode |
| DELETE | `/api/podcasts/Podcast/episodes/{episodeId:guid}` | — | Delete an episode |

### Podcast contributors: `Podcast/ContributorController`

| Method | Route | Body | Auth | Description |
|---|---|---|---|---|
| GET | `/api/podcasts/Contributor` | — | A, CC, QC | List podcast contributors |
| POST | `/api/podcasts/Contributor` | `CreatePodcastContributorRequest` | A, CC, QC | Create a podcast contributor |

### Lookup data

| Method | Route | Auth | Controller | Description |
|---|---|---|---|---|
| GET | `/api/podcasts/Category` | Authenticated | `CategoryController` | List categories |
| GET | `/api/podcasts/ContributorRole` | A, CC, QC | `ContributorRoleController` | List contributor roles |
| GET | `/api/podcasts/Language` | Authenticated | `LanguageController` | List languages |

---

## Other

| Method | Route | Auth | Description |
|---|---|---|---|
| GET | `/openapi/v1.json` | Public | OpenAPI document (Development environment only, via `MapOpenApi()`) |
