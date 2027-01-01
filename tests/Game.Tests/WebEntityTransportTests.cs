using Game.Core;

namespace Game.Tests;

public partial class WebReconnectTests
{
    [Fact]
    public async Task Web_entities_are_delivered_and_actionable_while_telnet_remains_plain()
    {
        await using var host = await Start();
        using var web = await Client.Open(host);
        await web.Login("LinkedHero");
        using var telnet = new TelnetTestClient();
        await telnet.ConnectAsync("127.0.0.1", host.TelnetPort);
        await telnet.LoginAsync("TextHero", "password-text");

        await web.Send(new { op = "cmd", text = "i" });
        var inventory = await web.Wait(m => HasText(m, "(potion 2)"));
        var markup = inventory.GetProperty("markup").GetString()!;
        Assert.Contains("\uE000item|", markup);
        Assert.DoesNotContain("\uE000", inventory.GetProperty("text").GetString()!);

        await web.Send(new { op = "state" });
        var state = await web.Wait(m => Type(m) == "state" &&
            m.GetProperty("play").GetProperty("contextEntities").GetArrayLength() > 0 &&
            m.GetProperty("play").GetProperty("contextEntities").EnumerateArray().Any(e => e.GetProperty("name").GetString() == "TextHero"));
        var entities = state.GetProperty("play").GetProperty("contextEntities").EnumerateArray().ToList();
        var potions = entities.Where(e => e.GetProperty("type").GetString() == "item" &&
            e.GetProperty("actions").EnumerateArray().Any(a => a.GetProperty("id").GetString() == "drop")).ToList();
        var character = host.World.GetPlayer("LinkedHero")!.Character;
        var original = character.Inventory.Where(i => i.ShortId == "potion").ToList();
        Assert.Equal(2, potions.Count);

        await web.Send(new { op = "entity", @ref = potions[1].GetProperty("ref").GetString(), action = "drop" });
        await Until(() => { lock (host.State.Sync) return !character.Inventory.Contains(original[1]); });
        lock (host.State.Sync) Assert.Contains(original[0], character.Inventory);

        var other = entities.First(e => e.GetProperty("name").GetString() == "TextHero");
        await web.Send(new { op = "entity", @ref = other.GetProperty("ref").GetString(), action = "tell", input = "shared-event" });
        var telnetOutput = await telnet.WaitForAsync("shared-event");
        await telnet.SendAsync("i");
        telnetOutput = await telnet.WaitForAsync("(potion 2)");
        Assert.Contains("\x1b[", telnetOutput);
        Assert.Contains("Healing Potion", telnetOutput);
        foreach (var ch in new[] { WebEntityMarkup.Open, WebEntityMarkup.Sep, WebEntityMarkup.Close })
            Assert.DoesNotContain(ch.ToString(), telnetOutput);

        await web.Sync();
        var cursor = web.LastSeq;
        web.Abort();
        await Until(() => host.World.GetPlayer("LinkedHero")!.IsLinkDead);
        await telnet.SendAsync("tell LinkedHero replayed-linked-message");
        await Task.Delay(200);
        using var resumed = await Client.Open(host);
        await resumed.Resume(web);
        var replay = await resumed.Wait(m => HasText(m, "replayed-linked-message"));
        Assert.True(replay.GetProperty("seq").GetInt64() > cursor);
        Assert.Contains("\uE000player|", replay.GetProperty("markup").GetString()!);
    }
}
