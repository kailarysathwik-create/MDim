using System.Net;
using System.Text;
using MDim.Core.Lyrics;
using MDim.Core.Media;
using Xunit;

namespace MDim.Core.Tests;

public sealed class LrclibClientTests
{
    [Fact]
    public async Task FetchLyricsAsync_FallsBackToTitleOnly_WhenArtistDoesNotMatch()
    {
        var requestedUrls = new List<string>();
        var handler = new StubHttpMessageHandler(req =>
        {
            string url = req.RequestUri!.AbsoluteUri;
            requestedUrls.Add(url);

            if (url.Contains("/v2/search?q=Gulabi%20Kallu%20Rendu%20Mullu", StringComparison.Ordinal) &&
                !url.Contains("Yuvan", StringComparison.Ordinal))
            {
                return Json("""
                    [{"id":7727775,"trackName":"Gulabi Kallu Rendu Mullu","artistName":"Javed Ali","duration":264.0,"hasWordSync":false,"hasSyncedLyrics":true,"hasPlainLyrics":true}]
                    """);
            }

            if (url.Contains("/api/get/7727775", StringComparison.Ordinal))
            {
                return Json("""
                    {"id":7727775,"trackName":"Gulabi Kallu Rendu Mullu","artistName":"Javed Ali","duration":264.0,"syncedLyrics":"[00:35.59] Gulabi kallu rendu mullu\n[00:42.35] Jilebi vollo"}
                    """);
            }

            return Json("[]");
        });

        string tempDir = Path.Combine(Path.GetTempPath(), $"mdim-test-{Guid.NewGuid():N}");
        try
        {
            using var http = new HttpClient(handler);
            using var client = new LrclibClient(new LyricsDiskCache(tempDir), http);
            var track = new NowPlayingSnapshot(
                "Spotify",
                "Gulabi Kallu Rendu Mullu",
                "Yuvan Shankar Raja",
                "Govindudu Andarivaadele",
                TimeSpan.FromSeconds(264),
                TimeSpan.FromSeconds(10),
                DateTimeOffset.UtcNow,
                PlaybackState.Playing);

            var doc = await client.FetchLyricsAsync(track);

            Assert.Equal(LyricsKind.Lines, doc.Kind);
            Assert.Equal(2, doc.Lines.Count);
            Assert.Contains("Gulabi kallu", doc.Lines[0].Text, StringComparison.Ordinal);
            Assert.Contains(requestedUrls, u => u.Contains("q=Gulabi%20Kallu%20Rendu%20Mullu", StringComparison.Ordinal) && !u.Contains("Yuvan", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
