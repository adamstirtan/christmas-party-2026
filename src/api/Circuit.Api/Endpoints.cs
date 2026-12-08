using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Circuit.Api;

public sealed class Endpoints(Game game, ILogger<Endpoints> log)
{
    [Function("Health")]
    public IActionResult Health([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "health")] HttpRequest request) =>
        new JsonResult(new { ok = true });

    [Function("Players")]
    public Task<IActionResult> Players([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "players")] HttpRequest request) =>
        Run(request, async ct => await game.Join(await Body(request, ct), ct));

    [Function("PublicRead")]
    public Task<IActionResult> PublicRead([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "{resource:regex(^(stations|leaderboard|display|movie-votes|launch-high-scores|cookie-high-scores|ornament-high-scores|rooftop-high-scores|nes-high-scores|snowball-high-scores|eggnog-high-scores|tetris-high-scores|toss-high-scores|guestbook)$)}")] HttpRequest request, string resource) =>
        Run(request, ct => resource switch
        {
            "stations" => game.Stations(ct),
            "movie-votes" => game.MovieVotes(request.Headers["X-Player-Key"].ToString(), ct),
            "leaderboard" => game.Leaderboard(ct, request.Headers["X-Player-Key"].ToString()),
            "display" => game.Display(ct, request.Headers["X-Player-Key"].ToString()),
            "launch-high-scores" or "cookie-high-scores" or "ornament-high-scores" or "rooftop-high-scores" or
            "nes-high-scores" or "snowball-high-scores" or "eggnog-high-scores" or "tetris-high-scores" or "toss-high-scores"
                => game.StationHighScores(resource[..^"-high-scores".Length], request.Headers["X-Player-Key"].ToString(), ct),
            "guestbook" => game.Guestbook(ct),
            _ => game.Stations(ct),
        });

    [Function("Submissions")]
    public Task<IActionResult> Submissions([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "{resource:regex(^(attempts|guestbook|movie-votes)$)}")] HttpRequest request, string resource) =>
        Run(request, async ct =>
        {
            var body = await Body(request, ct);
            if (resource == "guestbook") return await game.SignGuestbook(body, ct);
            if (resource == "movie-votes") return await game.SaveMovieVotes(Player(request), body, ct);
            return await game.Attempt(Player(request), body, ct);
        });

    [Function("GuestbookImage")]
    public Task<IActionResult> GuestbookImage([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "guestbook/{id}/image")] HttpRequest request, string id) =>
        Run(request, async ct => new FileContentResult(await game.GuestbookImage(id, ct), "image/jpeg"));

    [Function("ManageRead")]
    public Task<IActionResult> AdminRead([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "manage/players")] HttpRequest request) =>
        Run(request, game.AdminPlayers, admin: true);

    [Function("StationToggle")]
    public Task<IActionResult> Toggle([HttpTrigger(AuthorizationLevel.Anonymous, "patch", Route = "manage/stations/{slug}")] HttpRequest request, string slug) =>
        Run(request, async ct => await game.Toggle(slug, await Body(request, ct), ct), admin: true);

    [Function("ManageWrite")]
    public Task<IActionResult> AdminWrite([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "manage/{resource:regex(^(reset|points)$)}")] HttpRequest request, string resource) =>
        Run(request, async ct =>
        {
            var body = await Body(request, ct);
            return resource == "reset" ? await game.Reset(body, ct) : await game.ManualPoints(body, ct);
        }, admin: true);

    async Task<IActionResult> Run(HttpRequest request, Func<CancellationToken, Task<object>> work, bool admin = false)
    {
        var ct = request.HttpContext.RequestAborted;
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        try
        {
            if (admin) game.Admin(Pin(request));
            await game.Gate.WaitAsync(ct);
            try
            {
                var result = await work(ct);
                return result is IActionResult response ? response : new OkObjectResult(result);
            }
            finally { game.Gate.Release(); }
        }
        catch (ApiError ex)
        {
            log.LogWarning("Circuit request {Path} returned {Status}: {Message}", request.Path, ex.Status, ex.Message);
            return new ObjectResult(new { error = ex.Message }) { StatusCode = ex.Status };
        }
    }

    static string Pin(HttpRequest request) => request.Headers["X-Admin-Pin"].ToString();

    static string Player(HttpRequest request)
    {
        var key = request.Headers["X-Player-Key"].ToString();
        return key.Length == 48 && key.All(Uri.IsHexDigit) ? key : throw new ApiError(401, "Join before playing.");
    }

    static async Task<JsonObject> Body(HttpRequest request, CancellationToken ct)
    {
        const int limit = 105_000;
        if (request.ContentLength > limit) throw new ApiError(413, "Submission is too large.");
        var buffer = new byte[limit + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
        if (length > limit) throw new ApiError(413, "Submission is too large.");
        try { return JsonNode.Parse(buffer.AsSpan(0, length)) as JsonObject ?? throw new ApiError(400, "Expected a JSON object."); }
        catch (JsonException) { throw new ApiError(400, "Invalid JSON submission."); }
    }
}
