# Stirtan Christmas 2026

A mobile-first Christmas party game app with seven challenges, a live projector scoreboard, a guestbook, and a host dashboard. Guests join with just a name and can choose games in any order or scan a QR sign. The browser remembers their player key; use the same browser when scanning each code.

Use the Games page to play, sign the guestbook, or view the scoreboard. Use **Back to Games** in the header to return. Your total party points appear at the top right. Open the menu at the top left for **Log out** and **TV Screensaver**. Logging out clears the player session in this browser and returns to the join form. Points stay on the leaderboard under the original name and do not transfer to a new player. On the scoreboard and station high-score lists, your row is outlined and labeled **You** wherever it appears.

Guests must join by name to open the games, scoreboard, or guestbook in the app. If the name is already in use, guests can choose another name or confirm and continue with a new session on the same leaderboard entry. The join point is awarded only the first time a name is used. Direct links return guests to the requested page after joining. Join by name on the projector browser before opening the scoreboard or TV screensaver.

## Set up Airtable

Create these tables in a dedicated party base. Field names are case-sensitive. **Text** means single-line text; **long text** means a plain long-text field; **number** is an integer number; **date** includes time. Use a personal access token scoped to this base with `data.records:read` and `data.records:write`.

| Table | Fields |
| --- | --- |
| Players | `Name`, `PlayerKey` (text); `CreatedAt`, `LastSeenAt` (date) |
| Stations | `Slug`, `Name`, `Type` (text); `Points`, `SortOrder` (number); `Active` (checkbox) |
| Attempts | `PlayerKey`, `PlayerName`, `StationSlug` (text); `Score`, `PointsAwarded` (number); `CompletedAt` (date); `MetadataJson` (long text) |
| Photos | `PlayerKey`, `PlayerName`, `StationSlug`, `Status` (text); `ImageUrl` (**long text**, not a URL field); `CreatedAt` (date) |
| Events | `PlayerKey`, `PlayerName`, `Type`, `Message` (text); `Points` (number); `CreatedAt` (date) |
| Settings (reserved) | `Key` (text); `Value` (long text) |
| Guestbook | `Name` (text); `Message`, `ImageUrl` (long text); `CreatedAt` (date) |
| MovieVotes | `PlayerName`, `PlayerKey`, `UpdatedAt` (text); `Allocations` (long text); `BonusCanes` (number) |

The Christmas Movie Showdown at `/movies` awards no party points. Each guest
starts with 3 candy canes to allocate across ten movies, can split them or
stack them on one movie, spend only some of them, and change votes any time.
Every completed Video Armageddon play earns one more candy cane. Votes are
keyed by player name, so rejoining with the same name keeps them. The
scoreboard and TV screensaver show the top 3 movies. Movie box art goes in
`src/app/public/movies/<slug>.jpg`; until it is supplied the page shows
styled title-card placeholders.

Import the sample CSV in [`data/`](./data/) into an **existing** Stations table, or add the rows by hand. Mark all desired rows `Active`, preserve the provided slugs/types, and enter nonnegative point values. Avoid editing score tables while the game is running.

No Airtable changes are required to retire the hidden QR hunt. Existing `hidden` station rows can stay in Airtable: the app ignores them for new claims and station listings. Previously earned points remain in the Attempts table and count toward the leaderboard.

The app reads station points from Airtable. To apply the updated sample values to an existing party, set `Points` to `5` on the `cookie` and `ornament` rows without reimporting the CSV.

Scores are calculated from the Airtable Attempts and Events records. The scoreboard ticker combines current station records with host adjustments. Cookie and eggnog keep the best score in normal party operation, with writes serialized per Functions worker and Airtable upserts keyed on player/station. Airtable does not provide a compare-and-swap for simultaneous best-score writes across worker instances, and another worker can serve cached standings for up to 15 seconds. This is designed for a small, trust-based house party, not a high-concurrency competition. A new browser or clearing browser data creates a new player; names are not identities. Monitor the Airtable request quota, especially if using a free plan.

## Configure the API

For local use, copy [`local.settings.example.json`](./src/api/Circuit.Api/local.settings.example.json) to `local.settings.json` in the same directory and fill in the `Values`. In Azure, configure the same game settings under the Static Web App's environment variables. Keep all of them out of Vite and Git.

| Setting | Value |
| --- | --- |
| `AIRTABLE_API_KEY`, `AIRTABLE_BASE_ID` | Airtable token and base ID |
| `ADMIN_PIN` | A long random host passcode (up to 128 characters); not a shared guest PIN |
| `AIRTABLE_PLAYERS_TABLE`, `AIRTABLE_STATIONS_TABLE`, `AIRTABLE_ATTEMPTS_TABLE`, `AIRTABLE_PHOTOS_TABLE`, `AIRTABLE_EVENTS_TABLE`, `AIRTABLE_GUESTBOOK_TABLE` | Optional table-name/ID overrides; defaults are the names above |

The app stores compressed JPEG data URLs directly in Airtable’s `Photos.ImageUrl` and `Guestbook.ImageUrl` long-text fields (up to 100,000 characters). There is no separate photo storage service. The API serves approved images through the app; pending images require the admin passcode. Approval makes the photo and guest name visible to anyone with the site address. Use photos with consent and reset or delete party data afterward.

If an earlier deployment stored photos in Azure Blob Storage, those files are not migrated or deleted automatically. Save any files you want to keep before removing the old storage resources. Old Airtable rows containing blob URLs will no longer display.

## Run locally and deploy

Requirements: Node.js 24, .NET 10 SDK, and Azure Functions Core Tools v4. Start each in a separate terminal:

```sh
cd src/api/Circuit.Api
func start
```

```sh
cd src/app
npm ci
npm run dev
```

Open `http://localhost:5173`. Use the deployed HTTPS address for phone QR codes and camera/motion permissions; desktop `localhost` is also a secure context. The cookie game requires a camera; its model and WASM load from Google and jsDelivr, and video is processed locally and never uploaded. Eggnog is a tap game and does not require motion sensors.

Create an Azure Static Web App with a managed API and configure the settings above. Set the repository secret `AZURE_STATIC_WEB_APPS_API_TOKEN`. [`cicd.yml`](./.github/workflows/cicd.yml) builds the Vue app and publishes the Windows .NET 10 isolated Functions API; pushes to `main` deploy both. Manual workflow runs build and test only; they do not deploy. GitHub Pages cannot run this API. No live Azure resources are created by the repository itself.

1. Open `/display` for the scoreboard or `/screensaver` for the projector view with the join QR code. Guests can also open the party site directly.
2. Open `/admin` to approve photos, open or close stations, adjust scores, or clear party records. Reset preserves the station and question setup but removes guest sessions, attempts, adjustments, photos, and guestbook signings. Confirm the base belongs to this party first.

Run `npm --prefix src/app run build`, `dotnet build src/api/Circuit.Api`, and `dotnet run --project tests/Circuit.Checks` from the repository root to validate changes. The checks use an in-memory Airtable test double, not a live base.
