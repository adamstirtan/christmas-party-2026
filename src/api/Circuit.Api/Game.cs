using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;

namespace Circuit.Api;

public sealed class Game(Airtable db, IConfiguration settings)
{
    public readonly SemaphoreSlim Gate = new(1);
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static DateTimeOffset Now => DateTimeOffset.UtcNow;
    static string Timestamp => Now.ToString("O");
    static string Key() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    static bool Matches(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
    static T Parse<T>(string value)
    {
        try { return JsonSerializer.Deserialize<T>(value, Json) ?? throw new ApiError(502, "An Airtable configuration value is missing."); }
        catch (JsonException) { throw new ApiError(502, "An Airtable configuration field contains invalid JSON."); }
    }
    static string Text(JsonObject body, string field, int max) => body[field] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length <= max
        ? text : throw new ApiError(400, $"Invalid {field}.");
    static int Number(JsonObject body, string field, int min, int max) => body[field] is JsonValue value && value.TryGetValue<int>(out var n) && n >= min && n <= max
        ? n : throw new ApiError(400, $"Invalid {field}.");

    public void Admin(string pin)
    {
        var expected = settings["ADMIN_PIN"];
        if (string.IsNullOrWhiteSpace(expected)) throw new ApiError(503, "The host must configure ADMIN_PIN.");
        if (pin.Length > 128 || !Matches(pin, expected)) throw new ApiError(403, "Incorrect admin PIN.");
    }

    static string NameKey(string name) => string.Join(' ', name.Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    public async Task<object> Join(JsonObject body, CancellationToken ct)
    {
        var name = Text(body, "name", 40).Trim();
        if (name.Length == 0 || name.Any(char.IsControl)) throw new ApiError(400, "Enter a name of 1–40 characters.");
        if ((await Guests(ct)).Any(player => NameKey(player.Text("Name")) == NameKey(name)))
            throw new ApiError(409, "That name is taken. Choose another name.");
        var playerKey = Key();
        await db.Create("Players", new { Name = name, PlayerKey = playerKey, CreatedAt = Timestamp, LastSeenAt = Timestamp, TotalScore = 0 }, ct);
        await db.Create("Events", new { PlayerKey = playerKey, PlayerName = name, Type = "Join", Message = "joined the party", Points = 1, CreatedAt = Timestamp }, ct);
        return new { name, playerKey, points = 1 };
    }

    async Task<Row> Player(string key, CancellationToken ct) => (await db.List("Players", ct)).FirstOrDefault(p => p.Text("PlayerKey") == key)
        ?? throw new ApiError(401, "This player session has expired. Join again.");

    async Task<Row> Station(string slug, CancellationToken ct, bool active = true)
    {
        var station = (await db.List("Stations", ct)).FirstOrDefault(s => s.Text("Slug") == slug);
        if (station is null || active && !station.Flag("Active")) throw new ApiError(404, "This station is not available.");
        return station;
    }

    public async Task<object> Stations(CancellationToken ct) => (await db.List("Stations", ct)).OrderBy(s => s.Number("SortOrder")).Select(s => new
    {
        slug = s.Text("Slug"), name = s.Text("Name"), type = s.Text("Type"), points = s.Number("Points"), active = s.Flag("Active"),
    }).ToArray();

    public async Task<object> Attempt(string key, JsonObject body, CancellationToken ct)
    {
        var player = await Player(key, ct);
        var station = await Station(Text(body, "slug", 80), ct);
        if (station.Text("Type") == "launch")
        {
            var distance = Number(body, "score", 1, 100_000);
            return await AwardBestScore(player, station, distance, ct);
        }
        if (station.Text("Type") == "cookie")
        {
            var cookies = Number(body, "score", 1, 10_000);
            return await AwardBestScore(player, station, cookies, ct);
        }
        if (station.Text("Type") == "ornament")
        {
            var ornaments = Number(body, "score", 1, 10_000);
            return await AwardBestScore(player, station, ornaments, ct);
        }
        if (station.Text("Type") == "rooftop")
        {
            var rooftopScore = Number(body, "score", 1, 1_000_000);
            return await AwardBestScore(player, station, rooftopScore, ct);
        }
        if (station.Text("Type") == "nes")
        {
            var nesScore = Number(body, "score", 0, 999_999);
            return await AwardBestScore(player, station, nesScore, ct);
        }
        if (station.Text("Type") == "snowball")
        {
            var stacked = Number(body, "score", 0, 10_000);
            return await AwardBestScore(player, station, stacked, ct);
        }
        if (station.Text("Type") == "tetris")
        {
            var tetrisScore = Number(body, "score", 0, 999_999_999);
            return await AwardBestScore(player, station, tetrisScore, ct);
        }
        if (station.Text("Type") == "toss")
        {
            var tossScore = Number(body, "score", 0, 1_000_000);
            return await AwardBestScore(player, station, tossScore, ct);
        }
        if (station.Text("Type") == "eggnog")
        {
            var score = Number(body, "score", 1, 100);
            return await AwardBestScore(player, station, score, ct);
        }
        if (station.Text("Type") != "hidden") throw new ApiError(400, "Use the station's submission form.");
        if (!Matches(HiddenToken(station), Text(body, "token", 256))) throw new ApiError(403, "This hidden QR code is invalid.");
        return await Award(player, station, 1, 1, false, ct);
    }

    static string HiddenToken(Row station)
    {
        var config = Parse<JsonObject>(station.Text("ConfigJson"));
        return config["token"] is JsonValue value && value.TryGetValue<string>(out var token) && token.Length is >= 16 and <= 256
            ? token : throw new ApiError(503, "The host must configure each hidden station token.");
    }

    async Task<object> Award(Row player, Row station, int score, int max, bool replayable, CancellationToken ct)
    {
        // Read the current score before comparing; the REST upsert keeps one record per player/station.
        db.Invalidate("Attempts");
        var key = player.Text("PlayerKey");
        var slug = station.Text("Slug");
        var old = (await db.List("Attempts", ct)).FirstOrDefault(a => a.Text("PlayerKey") == key && a.Text("StationSlug") == slug);
        var previous = old?.Number("PointsAwarded") ?? 0;
        if (old is not null && (!replayable || old.Number("Score") >= score))
            return new { score = old.Number("Score"), points = previous, added = 0, unchanged = true };
        var points = Math.Max(previous, (int)((long)station.Number("Points") * score / max));
        await db.UpsertAttempt(new { PlayerKey = key, PlayerName = player.Text("Name"), StationSlug = slug, Score = score, PointsAwarded = points, CompletedAt = Timestamp }, ct);
        return new { score, points, added = points - previous, unchanged = false };
    }

    async Task<object> AwardBestScore(Row player, Row station, int score, CancellationToken ct)
    {
        db.Invalidate("Attempts");
        var key = player.Text("PlayerKey");
        var slug = station.Text("Slug");
        var old = (await db.List("Attempts", ct)).FirstOrDefault(a => a.Text("PlayerKey") == key && a.Text("StationSlug") == slug);
        var previousPoints = old?.Number("PointsAwarded") ?? 0;
        var bestScore = Math.Max(old?.Number("Score") ?? 0, score);
        var points = previousPoints + station.Number("Points");
        var unchanged = old is not null && score <= old.Number("Score");
        await db.UpsertAttempt(new { PlayerKey = key, PlayerName = player.Text("Name"), StationSlug = slug, Score = bestScore, PointsAwarded = points, CompletedAt = Timestamp }, ct);
        return new { score = bestScore, points, added = station.Number("Points"), unchanged };
    }

    public async Task<object> NesHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "nes")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), score = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.score)
        .Take(10)
        .ToArray();

    public async Task<object> RooftopHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "rooftop")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), score = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.score)
        .Take(10)
        .ToArray();

    public async Task<object> OrnamentHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "ornament")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), score = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.score)
        .Take(10)
        .ToArray();

    public async Task<object> CookieHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "cookie")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), score = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.score)
        .Take(10)
        .ToArray();

    public async Task<object> EggnogHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "eggnog")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), score = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.score)
        .Take(10)
        .ToArray();

    public async Task<object> SnowballHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "snowball")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), score = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.score)
        .Take(10)
        .ToArray();

    public async Task<object> TetrisHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "tetris")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), score = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.score)
        .Take(10)
        .ToArray();

    public async Task<object> TossHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "toss")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), score = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.score)
        .Take(10)
        .ToArray();

    public async Task<object> LaunchHighScores(CancellationToken ct) => (await db.List("Attempts", ct))
        .Where(a => a.Text("StationSlug") == "launch")
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new { name = group.First().Text("PlayerName"), distance = group.Max(a => a.Number("Score")) })
        .OrderByDescending(a => a.distance)
        .Take(10)
        .ToArray();

    const string JpegPrefix = "data:image/jpeg;base64,";
    static byte[] DecodeJpeg(string data)
    {
        if (!data.StartsWith(JpegPrefix, StringComparison.Ordinal)) throw new ApiError(400, "Upload a JPEG photo.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(data[JpegPrefix.Length..]); }
        catch (FormatException) { throw new ApiError(400, "Invalid JPEG encoding."); }
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8 || bytes[^2] != 0xff || bytes[^1] != 0xd9)
            throw new ApiError(400, "Invalid JPEG photo.");
        return bytes;
    }

    static object GuestbookPhotoInfo(Row entry) => new { id = entry.Id, name = entry.Text("Name"), status = "Approved", image = $"/api/guestbook/{entry.Id}/image" };

    static object GuestbookInfo(Row entry) => new
    {
        id = entry.Id,
        name = entry.Text("Name"),
        message = entry.Text("Message"),
        image = string.IsNullOrWhiteSpace(entry.Text("ImageUrl")) ? "" : $"/api/guestbook/{entry.Id}/image",
        createdAt = entry.Text("CreatedAt"),
    };

    public async Task<object> Guestbook(CancellationToken ct) => (await db.List("Guestbook", ct))
        .Where(entry => !string.IsNullOrWhiteSpace(entry.Text("Name")) && !string.IsNullOrWhiteSpace(entry.Text("Message")))
        .OrderBy(entry => entry.Text("CreatedAt"), StringComparer.Ordinal)
        .Select(GuestbookInfo)
        .ToArray();

    public async Task<object> SignGuestbook(JsonObject body, CancellationToken ct)
    {
        var name = Text(body, "name", 40).Trim();
        var message = Text(body, "message", 500).Trim();
        if (name.Length == 0 || name.Any(char.IsControl)) throw new ApiError(400, "Enter a name of 1–40 characters.");
        if (message.Length == 0 || message.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) throw new ApiError(400, "Enter a message of 1–500 characters.");
        var image = body["image"] is JsonValue value && value.TryGetValue<string>(out var data) ? data : "";
        if (image.Length > 100_000) throw new ApiError(400, "Invalid image.");
        if (image.Length > 0) DecodeJpeg(image);
        var created = await db.Create("Guestbook", new { Name = name, Message = message, ImageUrl = image, CreatedAt = Timestamp }, ct);
        return GuestbookInfo(created);
    }

    public async Task<byte[]> GuestbookImage(string id, CancellationToken ct)
    {
        var entry = (await db.List("Guestbook", ct)).FirstOrDefault(row => row.Id == id)
            ?? throw new ApiError(404, "Guestbook photo not found.");
        try { return DecodeJpeg(entry.Text("ImageUrl")); }
        catch (ApiError ex) when (ex.Status == 400)
        {
            throw new ApiError(502, "This guestbook entry does not contain a valid JPEG in Airtable.");
        }
    }

    public async Task<object> Toggle(string slug, JsonObject body, CancellationToken ct)
    {
        if (body["active"] is not JsonValue value || !value.TryGetValue<bool>(out var active)) throw new ApiError(400, "Invalid station state.");
        var station = await Station(slug, ct, false);
        await db.Update("Stations", station.Id, new { Active = active }, ct);
        return new { active };
    }

    public async Task<object> HiddenCodes(CancellationToken ct) => (await db.List("Stations", ct)).Where(s => s.Text("Type") == "hidden")
        .Select(s => new { slug = s.Text("Slug"), token = HiddenToken(s) }).ToArray();

    public async Task<object> ManualPoints(JsonObject body, CancellationToken ct)
    {
        var id = Text(body, "playerId", 80);
        var player = (await Guests(ct)).FirstOrDefault(p => p.Id == id) ?? throw new ApiError(404, "Player not found.");
        var points = Number(body, "points", -999, 999);
        if (points == 0) throw new ApiError(400, "Enter a nonzero point adjustment.");
        await db.Create("Events", new { PlayerKey = player.Text("PlayerKey"), PlayerName = player.Text("Name"), Type = "Manual", Message = "received a host adjustment", Points = points, CreatedAt = Timestamp }, ct);
        return new { points };
    }

    record Rank(string Name, int Score, int Completed);
    record Activity(string Name, string Message, int Points, string At);

    async Task<Row[]> Guests(CancellationToken ct) => (await db.List("Players", ct))
        .Where(p => !string.IsNullOrWhiteSpace(p.Text("PlayerKey")) && !string.IsNullOrWhiteSpace(p.Text("Name")))
        .OrderBy(p => p.Text("Name"), StringComparer.OrdinalIgnoreCase).ToArray();

    async Task<(Rank[] Rankings, Row[] Players, List<Row> Attempts, List<Row> Manual)> Standings(CancellationToken ct)
    {
        var players = await Guests(ct);
        var keys = players.Select(p => p.Text("PlayerKey")).ToHashSet(StringComparer.Ordinal);
        var attempts = (await db.List("Attempts", ct))
            .Where(a => keys.Contains(a.Text("PlayerKey")) && !string.IsNullOrWhiteSpace(a.Text("StationSlug"))).ToList();
        var manual = (await db.List("Events", ct))
            .Where(e => (e.Text("Type") == "Manual" || e.Text("Type") == "Join") && keys.Contains(e.Text("PlayerKey"))).ToList();
        var rankings = players.GroupBy(p => NameKey(p.Text("Name"))).Select(group =>
        {
            var groupKeys = group.Select(p => p.Text("PlayerKey")).ToHashSet(StringComparer.Ordinal);
            var groupAttempts = attempts.Where(a => groupKeys.Contains(a.Text("PlayerKey"))).ToArray();
            var stationPoints = groupAttempts.GroupBy(a => a.Text("StationSlug")).Select(station => station.Max(a => a.Number("PointsAwarded"))).Sum();
            var manualPoints = manual.Where(e => groupKeys.Contains(e.Text("PlayerKey"))).Sum(e => e.Number("Points"));
            var completed = groupAttempts.Select(a => a.Text("StationSlug")).Distinct(StringComparer.Ordinal).Count();
            return new Rank(group.First().Text("Name"), stationPoints + manualPoints, completed);
        }).OrderByDescending(p => p.Score).ThenByDescending(p => p.Completed).ToArray();
        return (rankings, players, attempts, manual);
    }

    public async Task<object> Leaderboard(CancellationToken ct) => (await Standings(ct)).Rankings;

    public async Task<object> AdminPlayers(CancellationToken ct) => (await Guests(ct))
        .Select(p => new { id = p.Id, name = p.Text("Name") }).ToArray();

    public async Task<object> Display(CancellationToken ct)
    {
        var (leaderboard, players, attempts, manual) = await Standings(ct);
        var stations = await db.List("Stations", ct);
        var stationNames = stations.ToDictionary(s => s.Text("Slug"), s => s.Text("Name"));
        var events = attempts.Select(a => new Activity(a.Text("PlayerName"), "posted a score at " + stationNames.GetValueOrDefault(a.Text("StationSlug"), "a station"), a.Number("PointsAwarded"), a.Text("CompletedAt")))
            .Concat(manual.Select(a => new Activity(a.Text("PlayerName"), a.Text("Message"), a.Number("Points"), a.Text("CreatedAt"))))
            .OrderByDescending(a => a.At, StringComparer.Ordinal).Take(12).ToArray();
        var photos = (await db.List("Guestbook", ct)).Where(entry => !string.IsNullOrWhiteSpace(entry.Text("ImageUrl"))).OrderBy(entry => entry.Text("CreatedAt"), StringComparer.Ordinal).Select(GuestbookPhotoInfo).ToArray();
        var progress = stations.Where(s => s.Flag("Active"))
            .GroupBy(s => s.Text("Type") == "hidden" ? "Hidden QR codes" : s.Text("Name"))
            .Select(group => new
            {
                sort = group.Min(s => s.Number("SortOrder")),
                name = group.Key,
                completed = attempts.Count(a => group.Any(s => s.Text("Slug") == a.Text("StationSlug"))),
                total = players.GroupBy(p => NameKey(p.Text("Name"))).Count() * group.Count(),
            })
            .OrderBy(p => p.sort)
            .Select(p => new { p.name, p.completed, p.total })
            .ToArray();
        var launchHighScores = await LaunchHighScores(ct);
        var cookieHighScores = await CookieHighScores(ct);
        var ornamentHighScores = await OrnamentHighScores(ct);
        var rooftopHighScores = await RooftopHighScores(ct);
        var nesHighScores = await NesHighScores(ct);
        var snowballHighScores = await SnowballHighScores(ct);
        var eggnogHighScores = await EggnogHighScores(ct);
        var tetrisHighScores = await TetrisHighScores(ct);
        var tossHighScores = await TossHighScores(ct);
        return new { leaderboard, events, photos, progress, launchHighScores, cookieHighScores, ornamentHighScores, rooftopHighScores, nesHighScores, snowballHighScores, eggnogHighScores, tetrisHighScores, tossHighScores };
    }

    public async Task<object> Reset(JsonObject body, CancellationToken ct)
    {
        if (Text(body, "confirm", 20) != "RESET") throw new ApiError(400, "Type RESET to clear party data.");
        db.Invalidate("Photos", "Attempts", "Events", "Players", "Guestbook");
        foreach (var table in new[] { "Photos", "Attempts", "Events", "Players", "Guestbook" }) await db.Clear(table, ct);
        return new { reset = true };
    }
}
