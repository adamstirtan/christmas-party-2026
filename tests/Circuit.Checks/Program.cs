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
foreach (var (slug, points) in new[] { ("hidden-1", 25), ("hidden-2", 10), ("cookie", 30), ("eggnog", 30), ("ornament", 30), ("launch", 30), ("rooftop", 30), ("nes", 30), ("trivia", 25), ("selfie", 20) })
    fake.Seed("Stations", new { Slug = slug, Name = slug, Type = slug.StartsWith("hidden") ? "hidden" : slug, Points = points, Active = true, ConfigJson = slug == "hidden-2" ? "{\"token\":\"second-hidden-qr-code\"}" : "{\"token\":\"secret-hidden-qr-code\"}" });
for (var i = 0; i < 6; i++)
    fake.Seed("Questions", new { Question = $"Question {i}", ChoicesJson = "[\"Yes\",\"No\",\"Maybe\",\"Never\"]", CorrectIndex = 0, Active = true });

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
var join = await Call(endpoints.Players, new { name = "  Guest " });
key = join["playerKey"]!.GetValue<string>();
Check(key.Length == 48 && join["name"]!.GetValue<string>() == "Guest", "Name-only join failed.");
fake.Seed("Players", new { Name = "Twin", PlayerKey = "twin-1", CreatedAt = "2026-12-04T00:00:00Z", LastSeenAt = "2026-12-04T00:00:00Z", TotalScore = 0 });
fake.Seed("Players", new { Name = "Twin", PlayerKey = "twin-2", CreatedAt = "2026-12-04T00:00:00Z", LastSeenAt = "2026-12-04T00:00:00Z", TotalScore = 0 });
fake.Seed("Attempts", new { PlayerKey = "twin-1", PlayerName = "Twin", StationSlug = "eggnog", Score = 50, PointsAwarded = 15, CompletedAt = "2026-12-04T00:00:00Z" });
fake.Seed("Attempts", new { PlayerKey = "twin-2", PlayerName = "Twin", StationSlug = "eggnog", Score = 50, PointsAwarded = 15, CompletedAt = "2026-12-04T00:00:00Z" });
fake.Seed("Attempts", new { PlayerKey = "twin-2", PlayerName = "Twin", StationSlug = "cookie", Score = 5, PointsAwarded = 5, CompletedAt = "2026-12-04T00:00:00Z" });
Check((await Call(r => endpoints.AdminRead(r, "players"), pin: "host-only")).AsArray().Count == 3, "Starter row appeared in the host's player list.");
await Call(endpoints.Players, new { name = " guest " }, 409);
Check(!(await Call(r => endpoints.PublicRead(r, "stations"))).ToJsonString().Contains("hidden-qr-code"), "Public stations leaked a hidden token.");
Task<JsonNode> Attempt(object body, int status = 200) => Call(r => endpoints.Submissions(r, "attempts"), body, status);
await Attempt(new { slug = "hidden-1", token = "wrong" }, 403);
var hidden = new { slug = "hidden-1", token = "secret-hidden-qr-code" };
var duplicate = await Task.WhenAll(Attempt(hidden), Attempt(hidden));
Check(duplicate.Sum(a => a["added"]!.GetValue<int>()) == 25, "Duplicate QR awarded points twice.");
var secondHidden = await Attempt(new { slug = "hidden-2", token = "second-hidden-qr-code" });
Check(secondHidden["added"]!.GetValue<int>() == 10, "Second hidden QR did not award its own points.");
await Attempt(new { slug = "eggnog", score = 50 });
var eggnogBest = await Attempt(new { slug = "eggnog", score = 100 });
var eggnogLower = await Attempt(new { slug = "eggnog", score = 25 });
Check(eggnogBest["added"]!.GetValue<int>() == 15 && eggnogLower["score"]!.GetValue<int>() == 100, "Eggnog replay changed the wrong score.");
var ornamentAward = await Attempt(new { slug = "ornament", score = 80 });
var ornamentHighScores = await Call(r => endpoints.PublicRead(r, "ornament-high-scores"));
Check(ornamentAward["added"]!.GetValue<int>() == 30 && ornamentAward["score"]!.GetValue<int>() == 80 && ornamentHighScores[0]!["score"]!.GetValue<int>() == 80, "Ornament high score was not recorded.");
var rooftopAward = await Attempt(new { slug = "rooftop", score = 1200 });
var rooftopHighScores = await Call(r => endpoints.PublicRead(r, "rooftop-high-scores"));
Check(rooftopAward["added"]!.GetValue<int>() == 24 && rooftopAward["score"]!.GetValue<int>() == 1200 && rooftopHighScores[0]!["score"]!.GetValue<int>() == 1200, "Rooftop high score was not recorded.");
var nesAward = await Attempt(new { slug = "nes", score = 12300 });
var nesHighScores = await Call(r => endpoints.PublicRead(r, "nes-high-scores"));
Check(nesAward["added"]!.GetValue<int>() == 24 && nesAward["score"]!.GetValue<int>() == 12300 && nesHighScores[0]!["score"]!.GetValue<int>() == 12300, "NES high score was not recorded.");
var launchAward = await Attempt(new { slug = "launch", score = 1500 });
Check(launchAward["added"]!.GetValue<int>() == 6 && launchAward["points"]!.GetValue<int>() == 6 && launchAward["score"]!.GetValue<int>() == 1500, "Launch did not award 2 points per launch without a distance bonus.");
var launchLower = await Attempt(new { slug = "launch", score = 300 });
Check(launchLower["added"]!.GetValue<int>() == 6 && launchLower["points"]!.GetValue<int>() == 12 && launchLower["score"]!.GetValue<int>() == 1500, "Launch replay did not add launch points while keeping the best distance.");
var launchHighScores = await Call(r => endpoints.PublicRead(r, "launch-high-scores"));
Check(launchHighScores.AsArray().Count == 1 && launchHighScores[0]!["distance"]!.GetValue<int>() == 1500 && launchHighScores[0]!["points"] is null, "Launch high scores did not list only the best distance.");
var cookieFirst = await Attempt(new { slug = "cookie", score = 6 });
var best = await Attempt(new { slug = "cookie", score = 13 });
var lower = await Attempt(new { slug = "cookie", score = 5 });
var cookieHighScores = await Call(r => endpoints.PublicRead(r, "cookie-high-scores"));
Check(cookieFirst["added"]!.GetValue<int>() == 6 && best["added"]!.GetValue<int>() == 7 && lower["score"]!.GetValue<int>() == 13 && cookieHighScores[0]!["score"]!.GetValue<int>() == 13, "Cookie high score replay changed the wrong score.");

var round = await Call(r => endpoints.PublicRead(r, "questions"));
var questions = round["questions"]!.AsArray();
Check(questions.Count == 5 && questions.Select(q => q!["prompt"]!.GetValue<string>()).Distinct().Count() == 5 &&
    questions.All(q => q!["choices"]!.AsArray().Count == 4 && q["correct"] is null), "Trivia leaked answers or did not return 5 unique 4-choice questions.");
var token = round["token"]!.GetValue<string>();
var answers = new[] { 0, 0, 1, -1, 0 };
await Call(endpoints.Trivia, new { token = token + "x", answers }, 400);
var quiz = await Call(endpoints.Trivia, new { token, answers });
var repeat = await Call(endpoints.Trivia, new { token, answers = new int[5] });
Check(quiz["points"]!.GetValue<int>() == 15 && repeat["added"]!.GetValue<int>() == 0, "Trivia grading or replay prevention failed.");

var jpeg = "data:image/jpeg;base64," + Convert.ToBase64String(new byte[] { 255, 216, 255, 217 });
await Call(r => endpoints.Submissions(r, "photos"), new { image = jpeg });
await Call(r => endpoints.Submissions(r, "photos"), new { image = jpeg }, 409);
await Call(r => endpoints.AdminRead(r, "photos"), status: 403);
var pending = await Call(r => endpoints.AdminRead(r, "photos"), pin: "host-only");
var id = pending[0]!["id"]!.GetValue<string>();
await Call(r => endpoints.PhotoImage(r, id), status: 403);
var before = await Call(r => endpoints.PublicRead(r, "display"));
Check(before["photos"]!.AsArray().Count == 0, "Pending photo appeared in public display.");
await Call(r => endpoints.Moderate(r, id, "approve"), pin: "host-only");
await Call(r => endpoints.Moderate(r, id, "approve"), pin: "host-only");
var guestbookEntry = await Call(r => endpoints.Submissions(r, "guestbook"), new { name = " Guest ", message = "Merry Christmas!", image = jpeg });
Check(guestbookEntry["name"]!.GetValue<string>() == "Guest" && guestbookEntry["image"]!.GetValue<string>().Contains("/image"), "Guestbook signing did not save the optional photo.");
var guestbook = await Call(r => endpoints.PublicRead(r, "guestbook"));
Check(guestbook.AsArray().Count == 1 && guestbook[0]!["message"]!.GetValue<string>() == "Merry Christmas!", "Guestbook list did not return the signing in received order.");
Check(await endpoints.GuestbookImage(Request(), guestbookEntry["id"]!.GetValue<string>()) is FileContentResult { ContentType: "image/jpeg" }, "Guestbook JPEG did not round-trip through Airtable.");
var display = await Call(r => endpoints.PublicRead(r, "display"));
Check(display["photos"]!.AsArray().Count == 1 && display["leaderboard"]!.AsArray().Count == 2 && display["leaderboard"]![0]!["score"]!.GetValue<int>() == 203 && display["leaderboard"]![1]!["name"]!.GetValue<string>() == "Twin" && display["leaderboard"]![1]!["score"]!.GetValue<int>() == 20 && display["launchHighScores"]![0]!["distance"]!.GetValue<int>() == 1500 && display["cookieHighScores"]![0]!["score"]!.GetValue<int>() == 13 && display["ornamentHighScores"]![0]!["score"]!.GetValue<int>() == 80 && display["rooftopHighScores"]![0]!["score"]!.GetValue<int>() == 1200 && display["nesHighScores"]![0]!["score"]!.GetValue<int>() == 12300, "Approval did not update the scoreboard exactly once.");
Check(await endpoints.PhotoImage(Request(), id) is FileContentResult { ContentType: "image/jpeg" } image &&
    image.FileContents.SequenceEqual(Convert.FromBase64String(jpeg.Split(',')[1])), "Approved JPEG did not round-trip through Airtable.");
await Call(r => endpoints.AdminWrite(r, "reset"), new { confirm = "not confirmed" }, 400, "host-only");
await Call(r => endpoints.AdminWrite(r, "reset"), new { confirm = "RESET" }, pin: "host-only");
Check((await Call(r => endpoints.PublicRead(r, "leaderboard"))).AsArray().Count == 0, "Reset did not clear rankings.");
Check((await Call(r => endpoints.PublicRead(r, "guestbook"))).AsArray().Count == 0, "Reset did not clear guestbook signings.");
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
