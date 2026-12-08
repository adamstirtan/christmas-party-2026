using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Circuit.Api;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

var fake = new FakeAirtable();
fake.Seed("Players", new { });
fake.Seed("Attempts", new { });
fake.Seed("Guestbook", new { });
fake.Seed("MovieVotes", new { });
foreach (var (slug, points) in new[] { ("cookie", 2), ("eggnog", 2), ("ornament", 2), ("launch", 2), ("rooftop", 2), ("nes", 10), ("snowball", 2), ("tetris", 2), ("toss", 2) })
    fake.Seed("Stations", new { Slug = slug, Name = slug, Type = slug, Points = points, Active = true });
fake.Seed("Stations", new { Slug = "hidden-1", Name = "Retired QR", Type = "hidden", Points = 40, Active = true, ConfigJson = "{\"token\":\"retired-test-token\"}" });

var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["AIRTABLE_API_KEY"] = "dummy", ["AIRTABLE_BASE_ID"] = "test", ["ADMIN_PIN"] = "host-only",
    ["TRIVIA_SIGNING_KEY"] = "dummy-test-key-with-at-least-32-characters",
    ["PHOTO_BLOB_CONNECTION_STRING"] = "unused-legacy-setting",
}).Build();
var endpoints = new Endpoints(new Game(new Airtable(fake, settings, NullLogger<Airtable>.Instance), settings), NullLogger<Endpoints>.Instance);
var key = "";

async Task<JsonNode> Call(Func<HttpRequest, Task<IActionResult>> action, object? body = null, int status = 200, string? pin = null)
{
    var result = await action(Request(body, pin));
    if (result is not ObjectResult response || response.StatusCode != status)
        throw new Exception($"Expected {status}, received {JsonSerializer.Serialize(result)}");
    return JsonSerializer.SerializeToNode(response.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
}

HttpRequest Request(object? body = null, string? pin = null)
{
    var req = new DefaultHttpContext().Request;
    if (key.Length > 0) req.Headers["X-Player-Key"] = key;
    if (pin is not null) req.Headers["X-Admin-Pin"] = pin;
    if (body is not null) req.Body = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(body));
    return req;
}

static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

await Call(endpoints.Players, new { name = "   " }, 400);
var empty = await Call(r => endpoints.PublicRead(r, "display"));
Check(empty["leaderboard"]!.AsArray().Count == 0 && empty["events"]!.AsArray().Count == 0 &&
    empty["progress"]!.AsArray().All(p => p!["total"]!.GetValue<int>() == 0), "Starter rows appeared on the empty scoreboard.");
Check(empty["progress"]!.AsArray().Count == 9, "Retired QR station appeared in scoreboard progress.");
var join = await Call(endpoints.Players, new { name = "  Guest " });
key = join["playerKey"]!.GetValue<string>();
Check(key.Length == 48 && join["name"]!.GetValue<string>() == "Guest" && join["points"]!.GetValue<int>() == 1, "Name-only join failed or did not award the join point.");
fake.Seed("Players", new { Name = "Twin", PlayerKey = "twin-1", CreatedAt = "2026-12-04T00:00:00Z", LastSeenAt = "2026-12-04T00:00:00Z" });
fake.Seed("Players", new { Name = "Twin", PlayerKey = "twin-2", CreatedAt = "2026-12-04T00:00:00Z", LastSeenAt = "2026-12-04T00:00:00Z" });
fake.Seed("Attempts", new { PlayerKey = "twin-1", PlayerName = "Twin", StationSlug = "eggnog", Score = 50, PointsAwarded = 15, CompletedAt = "2026-12-04T00:00:00Z" });
fake.Seed("Attempts", new { PlayerKey = "twin-2", PlayerName = "Twin", StationSlug = "eggnog", Score = 50, PointsAwarded = 15, CompletedAt = "2026-12-04T00:00:00Z" });
fake.Seed("Attempts", new { PlayerKey = "twin-2", PlayerName = "Twin", StationSlug = "cookie", Score = 5, PointsAwarded = 5, CompletedAt = "2026-12-04T00:00:00Z" });
Check((await Call(endpoints.AdminRead, pin: "host-only")).AsArray().Count == 3, "Starter row appeared in the host's player list.");
var joinedRank = (await Call(r => endpoints.PublicRead(r, "leaderboard"))).AsArray().Single(row => row!["isYou"]!.GetValue<bool>())!;
Check(joinedRank["name"]!.GetValue<string>() == "Guest" && joinedRank["score"]!.GetValue<int>() == 1, "The player's starting total was not identified.");
await Call(endpoints.Players, new { name = " guest " }, 409);
Check((await Call(r => endpoints.PublicRead(r, "stations"))).AsArray().All(s => s!["type"]!.GetValue<string>() != "hidden"), "Retired QR station appeared in the station list.");
await Call(r => endpoints.Toggle(r, "hidden-1"), new { active = false }, status: 404, pin: "host-only");
Task<JsonNode> Attempt(object body, int status = 200) => Call(r => endpoints.Submissions(r, "attempts"), body, status);
await Attempt(new { slug = "hidden-1", token = "retired-test-token" }, 404);
fake.Seed("Attempts", new { PlayerKey = key, PlayerName = "Guest", StationSlug = "hidden-1", Score = 1, PointsAwarded = 40, CompletedAt = "2026-12-04T00:00:00Z" });
await Attempt(new { slug = "eggnog", score = 50 });
var eggnogBest = await Attempt(new { slug = "eggnog", score = 100 });
var eggnogLower = await Attempt(new { slug = "eggnog", score = 25 });
Check(eggnogBest["added"]!.GetValue<int>() == 2 && eggnogLower["added"]!.GetValue<int>() == 2 && eggnogLower["points"]!.GetValue<int>() == 6 && eggnogLower["score"]!.GetValue<int>() == 100, "Eggnog replay did not award playing points or changed the wrong score.");
var ornamentAward = await Attempt(new { slug = "ornament", score = 80 });
var ornamentHighScores = await Call(r => endpoints.PublicRead(r, "ornament-high-scores"));
Check(ornamentAward["added"]!.GetValue<int>() == 2 && ornamentAward["score"]!.GetValue<int>() == 80 && ornamentHighScores[0]!["score"]!.GetValue<int>() == 80, "Ornament high score was not recorded.");
var rooftopAward = await Attempt(new { slug = "rooftop", score = 1200 });
var rooftopHighScores = await Call(r => endpoints.PublicRead(r, "rooftop-high-scores"));
Check(rooftopAward["added"]!.GetValue<int>() == 2 && rooftopAward["score"]!.GetValue<int>() == 1200 && rooftopHighScores[0]!["score"]!.GetValue<int>() == 1200, "Rooftop high score was not recorded.");
var nesAward = await Attempt(new { slug = "nes", score = 12300 });
var nesHighScores = await Call(r => endpoints.PublicRead(r, "nes-high-scores"));
Check(nesAward["added"]!.GetValue<int>() == 10 && nesAward["score"]!.GetValue<int>() == 12300 && nesHighScores[0]!["score"]!.GetValue<int>() == 12300, "NES high score was not recorded.");
Check(nesAward["candyCanes"]!.GetValue<int>() == 1 && nesAward["bonusCanes"]!.GetValue<int>() == 1 && nesAward["candyCaneAllowance"]!.GetValue<int>() == 4,
    "Video Armageddon did not award a bonus candy cane.");
var movieVotes = await Call(r => endpoints.PublicRead(r, "movie-votes"));
Check(movieVotes["movies"]!.AsArray().Count == 10 && movieVotes["allowance"]!.GetValue<int>() == 4 && movieVotes["remaining"]!.GetValue<int>() == 4,
    "Movie vote did not start with 3 base canes plus the Video Armageddon bonus.");
await Call(r => endpoints.Submissions(r, "movie-votes"), new { allocations = new Dictionary<string, int> { ["die-hard"] = 5 } }, 400);
await Call(r => endpoints.Submissions(r, "movie-votes"), new { allocations = new Dictionary<string, int> { ["not-a-movie"] = 1 } }, 400);
var savedVotes = await Call(r => endpoints.Submissions(r, "movie-votes"),
    new { allocations = new Dictionary<string, int> { ["die-hard"] = 3, ["muppet-christmas-carol"] = 1 } });
Check(savedVotes["spent"]!.GetValue<int>() == 4 && savedVotes["remaining"]!.GetValue<int>() == 0 &&
    savedVotes["movies"]!.AsArray().Single(m => m!["slug"]!.GetValue<string>() == "die-hard")!["canes"]!.GetValue<int>() == 3,
    "Candy cane allocations were not saved.");
// Partial spending and changing votes are allowed.
savedVotes = await Call(r => endpoints.Submissions(r, "movie-votes"),
    new { allocations = new Dictionary<string, int> { ["die-hard"] = 2, ["scrooged"] = 1 } });
Check(savedVotes["spent"]!.GetValue<int>() == 3 && savedVotes["remaining"]!.GetValue<int>() == 1,
    "Partial candy cane spending or changing votes failed.");
var tetrisAward = await Attempt(new { slug = "tetris", score = 12_034_560 });
var tetrisHighScores = await Call(r => endpoints.PublicRead(r, "tetris-high-scores"));
Check(tetrisAward["added"]!.GetValue<int>() == 2 && tetrisAward["score"]!.GetValue<int>() == 12_034_560 && tetrisHighScores[0]!["score"]!.GetValue<int>() == 12_034_560, "Tetris high score was not recorded.");
var snowballAward = await Attempt(new { slug = "snowball", score = 14 });
var snowballHighScores = await Call(r => endpoints.PublicRead(r, "snowball-high-scores"));
Check(snowballAward["added"]!.GetValue<int>() == 2 && snowballAward["score"]!.GetValue<int>() == 14 && snowballHighScores[0]!["score"]!.GetValue<int>() == 14, "Snowball high score was not recorded.");
var launchAward = await Attempt(new { slug = "launch", score = 1500 });
Check(launchAward["added"]!.GetValue<int>() == 2 && launchAward["points"]!.GetValue<int>() == 2 && launchAward["score"]!.GetValue<int>() == 1500, "Launch did not award fixed playing points without a distance bonus.");
var launchLower = await Attempt(new { slug = "launch", score = 300 });
Check(launchLower["added"]!.GetValue<int>() == 2 && launchLower["points"]!.GetValue<int>() == 4 && launchLower["score"]!.GetValue<int>() == 1500, "Launch replay did not award playing points or lost the best distance.");
var launchHighScores = await Call(r => endpoints.PublicRead(r, "launch-high-scores"));
Check(launchHighScores.AsArray().Count == 1 && launchHighScores[0]!["distance"]!.GetValue<int>() == 1500 && launchHighScores[0]!["points"] is null, "Launch high scores did not list only the best distance.");
var cookieFirst = await Attempt(new { slug = "cookie", score = 6 });
var best = await Attempt(new { slug = "cookie", score = 13 });
var lower = await Attempt(new { slug = "cookie", score = 5 });
var cookieHighScores = await Call(r => endpoints.PublicRead(r, "cookie-high-scores"));
Check(cookieFirst["added"]!.GetValue<int>() == 2 && best["added"]!.GetValue<int>() == 2 && lower["added"]!.GetValue<int>() == 2 && lower["points"]!.GetValue<int>() == 6 && lower["score"]!.GetValue<int>() == 13 && cookieHighScores[0]!["score"]!.GetValue<int>() == 13, "Cookie replay did not award playing points or changed the wrong score.");

var jpeg = "data:image/jpeg;base64," + Convert.ToBase64String(new byte[] { 255, 216, 255, 217 });
var guestbookEntry = await Call(r => endpoints.Submissions(r, "guestbook"), new { name = " Guest ", message = "Merry Christmas!", image = jpeg });
Check(guestbookEntry["name"]!.GetValue<string>() == "Guest" && guestbookEntry["image"]!.GetValue<string>().Contains("/image"), "Guestbook signing did not save the optional photo.");
var guestbook = await Call(r => endpoints.PublicRead(r, "guestbook"));
Check(guestbook.AsArray().Count == 1 && guestbook[0]!["message"]!.GetValue<string>() == "Merry Christmas!", "Guestbook list did not return the signing in received order.");
Check(await endpoints.GuestbookImage(Request(), guestbookEntry["id"]!.GetValue<string>()) is FileContentResult { ContentType: "image/jpeg" }, "Guestbook JPEG did not round-trip through Airtable.");
var display = await Call(r => endpoints.PublicRead(r, "display"));
Check(display["photos"]!.AsArray().Count == 1 && display["leaderboard"]!.AsArray().Count == 2 && display["leaderboard"]![0]!["score"]!.GetValue<int>() == 75 && display["leaderboard"]![1]!["name"]!.GetValue<string>() == "Twin" && display["leaderboard"]![1]!["score"]!.GetValue<int>() == 20 && display["launchHighScores"]![0]!["distance"]!.GetValue<int>() == 1500 && display["cookieHighScores"]![0]!["score"]!.GetValue<int>() == 13 && display["ornamentHighScores"]![0]!["score"]!.GetValue<int>() == 80 && display["rooftopHighScores"]![0]!["score"]!.GetValue<int>() == 1200 && display["nesHighScores"]![0]!["score"]!.GetValue<int>() == 12300 && display["snowballHighScores"]![0]!["score"]!.GetValue<int>() == 14 && display["eggnogHighScores"]![0]!["score"]!.GetValue<int>() == 100 && display["tetrisHighScores"]![0]!["score"]!.GetValue<int>() == 12_034_560, "Guestbook photo did not update the scoreboard exactly once.");
Check(display["movieTop3"]!.AsArray().Count == 2 &&
    display["movieTop3"]![0]!["slug"]!.GetValue<string>() == "die-hard" &&
    display["movieTop3"]![0]!["canes"]!.GetValue<int>() == 2 &&
    display["movieTop3"]![1]!["slug"]!.GetValue<string>() == "scrooged",
    "Scoreboard movie top 3 was wrong.");
await Attempt(new { slug = "toss", score = 42 });
var guestId = (await Call(endpoints.AdminRead, pin: "host-only")).AsArray()
    .Single(row => row!["name"]!.GetValue<string>() == "Guest")!["id"]!.GetValue<string>();
await Call(r => endpoints.AdminWrite(r, "points"), new { playerId = guestId, points = -77 }, pin: "host-only");
var adjustedRank = (await Call(r => endpoints.PublicRead(r, "leaderboard"))).AsArray().Single(row => row!["isYou"]!.GetValue<bool>())!;
Check(adjustedRank["score"]!.GetValue<int>() == 0, "A host adjustment did not update the player's total to zero.");
display = await Call(r => endpoints.PublicRead(r, "display"));
foreach (var boardName in new[] { "leaderboard", "launchHighScores", "cookieHighScores", "ornamentHighScores", "rooftopHighScores", "nesHighScores", "snowballHighScores", "eggnogHighScores", "tetrisHighScores", "tossHighScores" })
    Check(display[boardName]!.AsArray().Where(row => row!["isYou"]!.GetValue<bool>()).Single()!["name"]!.GetValue<string>() == "Guest", $"Wrong player highlighted on {boardName}.");
Check(!display.ToJsonString().Contains(key), "The scoreboard exposed the player key.");
foreach (var slug in new[] { "cookie", "eggnog", "ornament", "launch", "rooftop", "nes", "snowball", "tetris", "toss" })
{
    var scores = await Call(r => endpoints.PublicRead(r, $"{slug}-high-scores"));
    Check(scores.AsArray().Single(row => row!["isYou"]!.GetValue<bool>())!["name"]!.GetValue<string>() == "Guest" &&
        !scores.ToJsonString().Contains(key), $"Incorrect personalization on the {slug} station.");
}
key = new string('0', 48);
var publicScores = await Call(r => endpoints.PublicRead(r, "cookie-high-scores"));
Check(publicScores.AsArray().All(row => !row!["isYou"]!.GetValue<bool>()), "An unknown session marked a station score.");
var publicDisplay = await Call(r => endpoints.PublicRead(r, "display"));
Check(publicDisplay["leaderboard"]!.AsArray().All(row => !row!["isYou"]!.GetValue<bool>()) &&
    publicDisplay["cookieHighScores"]!.AsArray().All(row => !row!["isYou"]!.GetValue<bool>()), "An unknown session marked a scoreboard row.");
var confirmedJoin = await Call(endpoints.Players, new { name = " guest ", confirmDuplicateName = true });
key = confirmedJoin["playerKey"]!.GetValue<string>();
Check(key.Length == 48 && key != join["playerKey"]!.GetValue<string>() && confirmedJoin["points"]!.GetValue<int>() == 0,
    "Confirming a duplicate name must start a separate session without another join point.");
var sharedRank = (await Call(r => endpoints.PublicRead(r, "leaderboard"))).AsArray().Single(row => row!["isYou"]!.GetValue<bool>())!;
Check(sharedRank["name"]!.GetValue<string>() == "Guest" && sharedRank["score"]!.GetValue<int>() == 0,
    "The new session did not share the original leaderboard entry without changing its points.");
await Call(r => endpoints.AdminWrite(r, "reset"), new { confirm = "not confirmed" }, 400, "host-only");
await Call(r => endpoints.AdminWrite(r, "reset"), new { confirm = "RESET" }, pin: "host-only");
Check((await Call(r => endpoints.PublicRead(r, "leaderboard"))).AsArray().Count == 0, "Reset did not clear rankings.");
Check((await Call(r => endpoints.PublicRead(r, "guestbook"))).AsArray().Count == 0, "Reset did not clear guestbook signings.");
var resetVotes = await Call(r => endpoints.PublicRead(r, "movie-votes"));
Check(resetVotes["movies"]!.AsArray().All(m => m!["canes"]!.GetValue<int>() == 0) && resetVotes["allowance"]!.GetValue<int>() == 3,
    "Reset did not clear movie votes and bonus canes.");
Console.WriteLine("Circuit API checks passed.");

sealed class FakeAirtable : HttpMessageHandler, IHttpClientFactory
{
    readonly Dictionary<string, List<JsonObject>> tables = [];
    int nextId;
    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
    List<JsonObject> Table(string table) => tables.TryGetValue(table, out var rows) ? rows : tables[table] = [];
    public void Seed(string table, object fields) => Add(Table(table), JsonSerializer.SerializeToNode(fields)!);

    static JsonObject WriteFields(JsonNode fields)
    {
        var values = fields.AsObject();
        if (values.Any(field => !char.IsAsciiLetterUpper(field.Key[0])))
            throw new InvalidOperationException("Airtable write changed the case of a field name.");
        return values;
    }

    JsonObject Add(List<JsonObject> rows, JsonNode fields)
    {
        var record = new JsonObject { ["id"] = $"rec{++nextId}", ["fields"] = fields.DeepClone() };
        rows.Add(record);
        return record;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        var path = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var table = Table(path[2]);
        var body = request.Content is null ? null : await request.Content.ReadFromJsonAsync<JsonObject>(ct);
        object response;
        if (request.Method == HttpMethod.Get) response = new { records = table };
        else if (request.Method == HttpMethod.Post) response = Add(table, WriteFields(body!["fields"]!));
        else if (request.Method == HttpMethod.Delete)
        {
            var ids = uri.Query.TrimStart('?').Split('&').Select(part => part.Split('=')[1]).ToHashSet();
            table.RemoveAll(row => ids.Contains(row["id"]!.GetValue<string>()));
            response = new { records = Array.Empty<object>() };
        }
        else if (request.Method == HttpMethod.Patch && body!["performUpsert"] is JsonObject upsert)
        {
            var fields = WriteFields(body["records"]![0]!["fields"]!);
            var keys = upsert["fieldsToMergeOn"]!.AsArray().Select(key => key!.GetValue<string>()).ToArray();
            var record = table.SingleOrDefault(row => keys.All(key => JsonNode.DeepEquals(row["fields"]![key], fields[key])));
            if (record is null) record = Add(table, fields);
            else record["fields"] = fields.DeepClone();
            response = new { records = new[] { record } };
        }
        else if (request.Method == HttpMethod.Patch)
        {
            var row = table.Single(row => row["id"]!.GetValue<string>() == path[3]);
            foreach (var field in WriteFields(body!["fields"]!)) row["fields"]![field.Key] = field.Value?.DeepClone();
            response = row;
        }
        else throw new NotSupportedException(request.Method.Method);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(response) };
    }
}
