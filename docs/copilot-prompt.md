# Copilot Build Prompt

Build a Christmas scavenger hunt party game web app.

Context:
- Guests arrive at a house and see a projector outside showing a live high score board.
- Around the house are QR codes for little Christmas games and challenges.
- Guests join by entering only their name. No real authentication. Trust the guests, but prevent accidental duplicate scoring.
- The app should feel like a Christmas scavenger hunt that keeps people busy and mingling.
- Build it similar to the adamstirtan.net repository: Vue frontend, C# Azure Functions API, Airtable backend, Azure Static Web Apps hosting.
- GitHub Pages is acceptable only for a frontend-only demo. For the real app with Azure Functions and Airtable secrets, use Azure Static Web Apps.
- First inspect the repo structure and follow existing patterns for Vue, Azure Functions, Airtable access, environment variables, routing, and deployment.

Goal:
Create a mobile-first party game with a projector display page, QR-code stations, live leaderboard, photo submissions, and five stations:
1. Selfie Booth
2. Cookie Mouth Game
3. Hidden QR Code
4. Virtual Eggnog Chug
5. Christmas Trivia

Tech stack:
- Frontend: Vue 3 + TypeScript + Vite.
- API: C# Azure Functions.
- Backend data: Airtable.
- Hosting: Azure Static Web Apps with managed Functions.
- Keep Airtable API keys and admin secrets server-side only. Never expose them in the frontend.
- Use environment variables such as AIRTABLE_API_KEY, AIRTABLE_BASE_ID, AIRTABLE_PLAYERS_TABLE, AIRTABLE_STATIONS_TABLE, AIRTABLE_ATTEMPTS_TABLE, AIRTABLE_PHOTOS_TABLE, AIRTABLE_QUESTIONS_TABLE, AIRTABLE_EVENTS_TABLE, ADMIN_PIN, and optional Azure Blob Storage settings for photo files.

Airtable schema:
Players: Name, PlayerKey, CreatedAt, LastSeenAt, TotalScore.
Stations: Slug, Name, Type, Points, Active, SortOrder, ConfigJson.
Attempts: PlayerKey, PlayerName, StationSlug, Score, PointsAwarded, CompletedAt, MetadataJson.
Photos: PlayerKey, PlayerName, StationSlug, ImageUrl, Status, CreatedAt.
Questions: Question, ChoicesJson, CorrectIndex, Category, Active.
Events: PlayerKey, PlayerName, Type, Message, Points, CreatedAt.
Settings: Key, Value.

Photo storage:
- Airtable is the system of record for players, stations, attempts, scores, events, and photo metadata/status.
- Store photo image files in Azure Blob Storage if configured, and save the image URL in Airtable.
- If Blob Storage is not configured, implement a clearly marked fallback that stores a compressed JPEG data URL in Airtable for small party use.
- Compress and resize photos client-side before upload.

API endpoints:
- POST /api/players
- GET /api/stations
- GET /api/leaderboard
- GET /api/display
- POST /api/attempts
- POST /api/photos
- GET /api/questions
- POST /api/trivia/submit
- GET /api/admin/photos
- POST /api/admin/photos/{id}/approve
- POST /api/admin/photos/{id}/reject
- POST /api/admin/reset

Frontend routes:
- / join page, name only
- /stations station list
- /station/:slug QR station landing page
- /selfie Selfie Booth
- /cookie Cookie Mouth Game
- /eggnog Virtual Eggnog Chug
- /trivia Christmas Trivia
- /display projector high score board
- /admin photo approval, station toggles, manual points, reset
- /print-qr printable QR codes

Station details:
- Selfie Booth: camera or upload, preview, compress, submit. Approved photos appear on the projector slideshow.
- Cookie Mouth Game: use browser computer vision, preferably MediaPipe Tasks Vision FaceLandmarker, to detect mouth landmarks. Cookies move into frame. Collision is mouth center/radius overlap with cookie circles. Process video locally only. Fallback to tap-the-cookie if camera or face detection fails.
- Hidden QR Code: QR URL includes station slug and token. Scanning awards points once per player.
- Virtual Eggnog Chug: use accelerometer/device orientation where available. Tilt in the sweet spot fills the meter. Spill penalty for too much tilt or shake. Fallback to press-and-hold.
- Christmas Trivia: 5 random active questions, 4 choices, short timer, server-side validation where practical.

Projector display:
- /display is fullscreen and readable from across a driveway or room.
- Show live leaderboard, recent completions ticker, approved photo slideshow, station progress, and join QR code.
- Poll /api/display every 3 seconds.
- Add calibration mode with corner markers and safe-area guides for projection mapping.

Scoring:
- Prevent duplicate station points for the same PlayerKey and StationSlug.
- For replayable games, keep the best raw score and adjust points only if the new score beats the old one.
- Events feed the projector ticker.

Deployment:
- Add Azure Static Web Apps configuration with SPA fallback that excludes /api routes.
- Add GitHub Actions deployment following the existing repo pattern.
- Document required Azure app settings and Airtable setup in README.

Acceptance criteria:
- A guest can join with only a name.
- QR station links work on phones.
- Selfie photos can be submitted, approved, and shown on /display.
- Cookie game detects mouth position and cookie collisions in the browser, with fallback.
- Eggnog game uses motion sensors where available, with fallback.
- Hidden QR awards points once per player.
- Trivia awards points once per player.
- Leaderboard updates on the projector display within a few seconds.
- Airtable secrets are never exposed to the frontend.
- Build passes.
