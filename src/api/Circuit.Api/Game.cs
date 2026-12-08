using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;

namespace Circuit.Api;

public sealed class Game(Airtable db, IConfiguration settings)
{
    public readonly SemaphoreSlim Gate = new(1);
    static DateTimeOffset Now => DateTimeOffset.UtcNow;
    static string Timestamp => Now.ToString("O");
    static string Key() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    static bool Matches(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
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

    // Christmas movie vote. Everyone starts with 3 candy canes to allocate
    // across these ten movies, and each completed Video Armageddon play
    // earns one more. No party points are involved.
    static readonly (string Slug, string Title, int Year)[] Movies =
    [
        ("muppet-christmas-carol", "The Muppet Christmas Carol", 1992),
        ("scrooged", "Scrooged", 1988),
        ("a-christmas-story", "A Christmas Story", 1983),
        ("rudolph", "Rudolph the Red-Nosed Reindeer", 1964),
        ("elf", "Elf", 2003),
        ("home-alone", "Home Alone", 1990),
        ("christmas-vacation", "National Lampoon's Christmas Vacation", 1989),
        ("its-a-wonderful-life", "It's a Wonderful Life", 1946),
        ("the-grinch", "How the Grinch Stole Christmas", 1966),
        ("die-hard", "Die Hard", 1988),
    ];
    const int BaseCandyCanes = 3;

    static Dictionary<string, int> ParseAllocations(string json)
    {
        var result = Movies.ToDictionary(m => m.Slug, _ => 0);
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            if (JsonNode.Parse(json) is JsonObject obj)
                foreach (var movie in Movies)
                    if (obj[movie.Slug] is JsonValue value && value.TryGetValue<int>(out var canes))
                        result[movie.Slug] = Math.Max(0, canes);
        }
        catch (System.Text.Json.JsonException) { /* Treat a damaged row as no votes. */ }
        return result;
    }

    // One MovieVotes row per player name, so logging out and rejoining with
    // the same name keeps the same votes and bonus canes.
    async Task<Row?> MovieVoteRow(string playerName, CancellationToken ct) =>
        (await db.List("MovieVotes", ct))
            .Where(r => NameKey(r.Text("PlayerName")) == NameKey(playerName))
            .OrderByDescending(r => r.Text("UpdatedAt"), StringComparer.Ordinal)
            .FirstOrDefault();

    async Task<object> MovieVoteState(Row? player, CancellationToken ct)
    {
        var rows = (await db.List("MovieVotes", ct))
            .Where(r => !string.IsNullOrWhiteSpace(r.Text("PlayerName")))
            .GroupBy(r => NameKey(r.Text("PlayerName")))
            .Select(g => g.OrderByDescending(r => r.Text("UpdatedAt"), StringComparer.Ordinal).First())
            .ToArray();
        var totals = Movies.ToDictionary(m => m.Slug, _ => 0);
        foreach (var row in rows)
            foreach (var (slug, canes) in ParseAllocations(row.Text("Allocations")))
                totals[slug] += canes;
        var mine = player is null ? null : rows.FirstOrDefault(r => NameKey(r.Text("PlayerName")) == NameKey(player.Text("Name")));
        var myAllocations = ParseAllocations(mine?.Text("Allocations") ?? "");
        var bonusCanes = mine?.Number("BonusCanes") ?? 0;
        var allowance = BaseCandyCanes + bonusCanes;
        var spent = myAllocations.Values.Sum();
        return new
        {
            movies = Movies.Select(m => new
            {
                slug = m.Slug, title = m.Title, year = m.Year,
                canes = totals[m.Slug], myCanes = myAllocations[m.Slug],
            }).ToArray(),
            allowance,
            bonusCanes,
            spent,
            remaining = Math.Max(0, allowance - spent),
        };
    }

    public async Task<object> MovieVotes(string requestedKey, CancellationToken ct)
    {
        var player = (await Guests(ct)).FirstOrDefault(p => p.Text("PlayerKey") == requestedKey);
        return await MovieVoteState(player, ct);
    }

    public async Task<object> SaveMovieVotes(string key, JsonObject body, CancellationToken ct)
    {
        var player = await Player(key, ct);
        if (body["allocations"] is not JsonObject allocations) throw new ApiError(400, "Invalid allocations.");
        var row = await MovieVoteRow(player.Text("Name"), ct);
        var allowance = BaseCandyCanes + (row?.Number("BonusCanes") ?? 0);
        var clean = Movies.ToDictionary(m => m.Slug, _ => 0);
        foreach (var (slug, node) in allocations)
        {
            if (!clean.ContainsKey(slug)) throw new ApiError(400, "Unknown movie.");
            if (node is not JsonValue value || !value.TryGetValue<int>(out var canes) || canes < 0 || canes > allowance)
                throw new ApiError(400, "Invalid candy cane count.");
            clean[slug] = canes;
        }
        if (clean.Values.Sum() > allowance)
            throw new ApiError(400, $"You have {allowance} candy canes to spend.");
        var fields = new
        {
            PlayerName = player.Text("Name"),
            PlayerKey = key,
            Allocations = System.Text.Json.JsonSerializer.Serialize(clean),
            BonusCanes = row?.Number("BonusCanes") ?? 0,
            UpdatedAt = Timestamp,
        };
        if (row is null) await db.Create("MovieVotes", fields, ct);
        else await db.Update("MovieVotes", row.Id, fields, ct);
        db.Invalidate("MovieVotes");
        return await MovieVoteState(player, ct);
    }

    async Task<int> AwardBonusCandyCane(Row player, CancellationToken ct)
    {
        var row = await MovieVoteRow(player.Text("Name"), ct);
        var bonusCanes = (row?.Number("BonusCanes") ?? 0) + 1;
        var fields = new
        {
            PlayerName = player.Text("Name"),
            PlayerKey = player.Text("PlayerKey"),
            Allocations = row?.Text("Allocations") ?? "{}",
            BonusCanes = bonusCanes,
            UpdatedAt = Timestamp,
        };
        if (row is null) await db.Create("MovieVotes", fields, ct);
        else await db.Update("MovieVotes", row.Id, fields, ct);
        db.Invalidate("MovieVotes");
        return bonusCanes;
    }

    async Task<object[]> MovieTop3(CancellationToken ct)
    {
        var rows = (await db.List("MovieVotes", ct))
            .Where(r => !string.IsNullOrWhiteSpace(r.Text("PlayerName")))
            .GroupBy(r => NameKey(r.Text("PlayerName")))
            .Select(g => g.OrderByDescending(r => r.Text("UpdatedAt"), StringComparer.Ordinal).First())
            .ToArray();
        var totals = Movies.ToDictionary(m => m.Slug, _ => 0);
        foreach (var row in rows)
            foreach (var (slug, canes) in ParseAllocations(row.Text("Allocations")))
                totals[slug] += canes;
        // Exactly three, ties broken by title so the board is stable.
        return Movies
            .Select(m => new { slug = m.Slug, title = m.Title, year = m.Year, canes = totals[m.Slug] })
            .Where(m => m.canes > 0)
            .OrderByDescending(m => m.canes).ThenBy(m => m.title, StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .Cast<object>()
            .ToArray();
    }

    public async Task<object> Join(JsonObject body, CancellationToken ct)
    {
        var name = Text(body, "name", 40).Trim();
        if (name.Length == 0 || name.Any(char.IsControl)) throw new ApiError(400, "Enter a name of 1–40 characters.");
        var nameTaken = (await Guests(ct)).Any(player => NameKey(player.Text("Name")) == NameKey(name));
        if (nameTaken && !(body["confirmDuplicateName"] is JsonValue confirmation && confirmation.TryGetValue<bool>(out var confirmed) && confirmed))
            throw new ApiError(409, "Someone is already playing with that name.");
        var playerKey = Key();
        await db.Create("Players", new { Name = name, PlayerKey = playerKey, CreatedAt = Timestamp, LastSeenAt = Timestamp }, ct);
        var points = nameTaken ? 0 : 1;
        await db.Create("Events", new { PlayerKey = playerKey, PlayerName = name, Type = "Join", Message = "joined the party", Points = points, CreatedAt = Timestamp }, ct);
        return new { name, playerKey, points };
    }

    async Task<Row> Player(string key, CancellationToken ct) => (await db.List("Players", ct)).FirstOrDefault(p => p.Text("PlayerKey") == key)
        ?? throw new ApiError(401, "This player session has expired. Join again.");

    static bool IsGameStation(Row station) => station.Text("Type") != "hidden";

    async Task<Row> Station(string slug, CancellationToken ct, bool active = true)
    {
        var station = (await db.List("Stations", ct)).FirstOrDefault(s => s.Text("Slug") == slug && IsGameStation(s));
        if (station is null || active && !station.Flag("Active")) throw new ApiError(404, "This station is not available.");
        return station;
    }

    public async Task<object> Stations(CancellationToken ct) => (await db.List("Stations", ct)).Where(IsGameStation).OrderBy(s => s.Number("SortOrder")).Select(s => new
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
            var award = await AwardBestScore(player, station, nesScore, ct);
            // Every completed Video Armageddon play also earns a candy cane
            // for the Christmas movie vote.
            var bonusCanes = await AwardBonusCandyCane(player, ct);
            return new
            {
                award.score, award.points, award.added, award.unchanged,
                candyCanes = 1, bonusCanes, candyCaneAllowance = BaseCandyCanes + bonusCanes,
            };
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
        throw new ApiError(400, "Use the station's submission form.");
    }

    record AwardResult(int score, int points, int added, bool unchanged);

    async Task<AwardResult> AwardBestScore(Row player, Row station, int score, CancellationToken ct)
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
        return new AwardResult(bestScore, points, station.Number("Points"), unchanged);
    }

    record GameRank(string Name, int Score, bool IsYou);

    static GameRank[] HighScores(IEnumerable<Row> attempts, string slug, string? playerKey = null) => attempts
        .Where(a => a.Text("StationSlug") == slug)
        .GroupBy(a => NameKey(a.Text("PlayerName")))
        .Select(group => new GameRank(group.First().Text("PlayerName"), group.Max(a => a.Number("Score")),
            playerKey is not null && group.Any(a => a.Text("PlayerKey") == playerKey)))
        .OrderByDescending(a => a.Score)
        .Take(10)
        .ToArray();

    public async Task<object> StationHighScores(string slug, string requestedKey, CancellationToken ct)
    {
        var playerKey = requestedKey.Length == 48 && requestedKey.All(Uri.IsHexDigit) &&
            (await Guests(ct)).Any(player => player.Text("PlayerKey") == requestedKey) ? requestedKey : null;
        var scores = HighScores(await db.List("Attempts", ct), slug, playerKey);
        if (slug == "launch") return scores.Select(a => new { a.Name, distance = a.Score, a.IsYou }).ToArray();
        return scores;
    }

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

    public async Task<object> ManualPoints(JsonObject body, CancellationToken ct)
    {
        var id = Text(body, "playerId", 80);
        var player = (await Guests(ct)).FirstOrDefault(p => p.Id == id) ?? throw new ApiError(404, "Player not found.");
        var points = Number(body, "points", -999, 999);
        if (points == 0) throw new ApiError(400, "Enter a nonzero point adjustment.");
        await db.Create("Events", new { PlayerKey = player.Text("PlayerKey"), PlayerName = player.Text("Name"), Type = "Manual", Message = "received a host adjustment", Points = points, CreatedAt = Timestamp }, ct);
        return new { points };
    }

    record Rank(string Name, int Score, int Completed, bool IsYou);
    record Activity(string Name, string Message, int Points, string At);

    async Task<Row[]> Guests(CancellationToken ct) => (await db.List("Players", ct))
        .Where(p => !string.IsNullOrWhiteSpace(p.Text("PlayerKey")) && !string.IsNullOrWhiteSpace(p.Text("Name")))
        .OrderBy(p => p.Text("Name"), StringComparer.OrdinalIgnoreCase).ToArray();

    async Task<(Rank[] Rankings, Row[] Players, List<Row> Attempts, List<Row> Manual, List<Row> AllAttempts, string? PlayerKey)> Standings(CancellationToken ct, string requestedKey)
    {
        var players = await Guests(ct);
        var keys = players.Select(p => p.Text("PlayerKey")).ToHashSet(StringComparer.Ordinal);
        var playerKey = keys.Contains(requestedKey) ? requestedKey : null;
        var allAttempts = await db.List("Attempts", ct);
        var attempts = allAttempts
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
            return new Rank(group.First().Text("Name"), stationPoints + manualPoints, completed, playerKey is not null && groupKeys.Contains(playerKey));
        }).OrderByDescending(p => p.Score).ThenByDescending(p => p.Completed).ToArray();
        return (rankings, players, attempts, manual, allAttempts, playerKey);
    }

    public async Task<object> Leaderboard(CancellationToken ct, string requestedKey) => (await Standings(ct, requestedKey)).Rankings;

    public async Task<object> AdminPlayers(CancellationToken ct) => (await Guests(ct))
        .Select(p => new { id = p.Id, name = p.Text("Name") }).ToArray();

    public async Task<object> Display(CancellationToken ct, string requestedKey)
    {
        var (leaderboard, players, attempts, manual, allAttempts, playerKey) = await Standings(ct, requestedKey);
        var stations = await db.List("Stations", ct);
        var stationNames = stations.ToDictionary(s => s.Text("Slug"), s => s.Text("Name"));
        var events = attempts.Select(a => new Activity(a.Text("PlayerName"), "posted a score at " + stationNames.GetValueOrDefault(a.Text("StationSlug"), "a station"), a.Number("PointsAwarded"), a.Text("CompletedAt")))
            .Concat(manual.Select(a => new Activity(a.Text("PlayerName"), a.Text("Message"), a.Number("Points"), a.Text("CreatedAt"))))
            .OrderByDescending(a => a.At, StringComparer.Ordinal).Take(12).ToArray();
        var photos = (await db.List("Guestbook", ct)).Where(entry => !string.IsNullOrWhiteSpace(entry.Text("ImageUrl"))).OrderBy(entry => entry.Text("CreatedAt"), StringComparer.Ordinal).Select(GuestbookPhotoInfo).ToArray();
        var progress = stations.Where(s => s.Flag("Active") && IsGameStation(s))
            .GroupBy(s => s.Text("Name"))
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
        GameRank[] Scores(string slug) => HighScores(allAttempts, slug, playerKey);
        var launchHighScores = Scores("launch").Select(a => new { a.Name, distance = a.Score, a.IsYou }).ToArray();
        var cookieHighScores = Scores("cookie");
        var ornamentHighScores = Scores("ornament");
        var rooftopHighScores = Scores("rooftop");
        var nesHighScores = Scores("nes");
        var snowballHighScores = Scores("snowball");
        var eggnogHighScores = Scores("eggnog");
        var tetrisHighScores = Scores("tetris");
        var tossHighScores = Scores("toss");
        var movieTop3 = await MovieTop3(ct);
        return new { leaderboard, events, photos, progress, launchHighScores, cookieHighScores, ornamentHighScores, rooftopHighScores, nesHighScores, snowballHighScores, eggnogHighScores, tetrisHighScores, tossHighScores, movieTop3 };
    }

    public async Task<object> Reset(JsonObject body, CancellationToken ct)
    {
        if (Text(body, "confirm", 20) != "RESET") throw new ApiError(400, "Type RESET to clear party data.");
        db.Invalidate("Photos", "Attempts", "Events", "Players", "Guestbook", "MovieVotes");
        foreach (var table in new[] { "Photos", "Attempts", "Events", "Players", "Guestbook", "MovieVotes" }) await db.Clear(table, ct);
        return new { reset = true };
    }
}
