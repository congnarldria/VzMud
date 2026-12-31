using System.Net.Http;
using System.Text.Json;
using Game.Core;

namespace Game.Tests;

public partial class WebReconnectTests
{
    [Fact]
    public async Task Web_resume_silently_preserves_saved_language_and_only_explicit_tap_changes_it()
    {
        await using var host = await Start();
        using var first = await Client.Open(host);
        await first.Login("LanguageHero");

        var player = host.World.GetPlayer("LanguageHero")!;
        await first.Send(new { op = "cmd", text = "lang zh-TW", languageTap = true });
        await first.Wait(m => HasText(m, "語言已設為 zh-TW。"));
        await first.Sync();
        Assert.Equal("zh-TW", player.Character.Lang);
        Assert.Single(first.All(), m => HasText(m, "語言已設為"));

        using var second = await Client.Open(host);
        var auth = await second.Resume(first);
        Assert.Equal("zh-TW", auth.GetProperty("lang").GetString());
        await second.Sync();
        Assert.Equal("zh-TW", player.Character.Lang);

        // An automatic language command from an old or reconnecting client is ignored.
        await second.Send(new { op = "cmd", text = "lang en" });
        await second.Send(new { op = "state" });
        await second.Sync();
        await second.Sync();
        Assert.Equal("zh-TW", player.Character.Lang);
        Assert.DoesNotContain(second.All(), m => HasText(m, "Language set to") ||
                                                  HasText(m, "語言已設為"));

        player.Character.Lang = "zh-TW";
        await second.Send(new { op = "cmd", text = "lang en", languageTap = true });
        await second.Wait(m => HasText(m, "Language set to en."));
        await second.Sync();
        Assert.Equal("en", player.Character.Lang);
        Assert.Single(second.All(), m => HasText(m, "Language set to en."));

        using var http = new HttpClient();
        var html = await http.GetStringAsync($"http://127.0.0.1:{host.WebPort}/");
        Assert.Contains("if(!e.isTrusted || !isReady() || !play || !play.lang || langChangePending)", html);
        Assert.Contains("function syncLanguage(saved)", html);
        Assert.DoesNotContain("$(\"btnLang\").onclick", html);
        var occurrences = html.Split("\"lang \" + target").Length - 1;
        Assert.Equal(1, occurrences);
    }
}
