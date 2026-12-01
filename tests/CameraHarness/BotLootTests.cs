using EFT;
using EFT.InventoryLogic;
using Horizon;
using UnityEngine;

internal static class BotLootTests
{
    internal static void Run(Action<bool, string> check)
    {
        var world = new GameWorld();
        var bot = new Player { IsAI = true, ProfileId = "bot" };
        var teammate = new Player { ProfileId = "teammate" };
        world.RegisterPlayer(bot);
        world.RegisterPlayer(teammate);
        var roster = new BotRoster();
        var camera = new Camera();
        var inv = bot.InventoryController!;
        var scope = new Item { Id = "scope", ShortName = "<b>TAC30</b>" };
        inv.Add(scope);
        roster.Refresh(world, 0, includeHumans: true, lootCamera: camera, lootDistance: 25);
        var feed = roster.Bots.Single().Pickups!;
        check(feed.Notices.Count == 0 && inv.Views.Count == 1 && teammate.InventoryController!.Views.Count == 0,
            "Watching a raid starts with empty notifications and only subscribes to bots");
        Time.unscaledTime = 1;
        inv.Add(scope, CommandStatus.Begin);
        inv.Add(scope, CommandStatus.Failed);
        inv.Add(new Ammo());
        check(feed.Notices.Count == 0, "Failed moves, pending moves and ammo do not create loot");
        inv.Remove(scope);
        Time.unscaledTime = 4;
        inv.Add(scope);
        check(feed.Notices.Count == 0, "Moving owned gear or reinstalling a magazine is silent");
        camera.transform.position = new Vector3(0, 25.1f, 0);
        inv.Add(new Item { Id = "far", ShortName = "Distant loot" });
        camera.transform.position = new Vector3(0, 0, 25);
        check(feed.Notices.Count == 0 && !feed.HasVisibleText(4), "Approaching a bot never reveals a pickup made outside camera range");
        var attachment = new Item { Id = "stripped", ShortName = "<color=red>TAC30</color>" };
        inv.Add(attachment);
        inv.Add(attachment);
        var stack = new Item { Id = "cash", ShortName = "RUB", StackObjectsCount = 1200 };
        inv.Add(stack);
        check(feed.Notices.Select(n => n.Text).SequenceEqual(new[] { "+ TAC30", "+ RUB ×1200" }),
            "A newly acquired attachment and stack display once, with a clean localized name and quantity");
        check(feed.HasVisibleText(6.99f) && !feed.HasVisibleText(7), "Pickup text expires after three seconds");
        camera.transform.position = new Vector3(0, 0, 25.1f);
        check(!feed.HasVisibleText(4.1f), "Moving the camera away immediately hides an active animation");
        roster.Refresh(world, .1f, includeHumans: true, lootCamera: camera, lootDistance: 30);
        check(feed.HasVisibleText(4.1f), "Changing just the radius takes effect before the next roster refresh");
        camera.transform.position = default;
        for (int i = 0; i < 6; i++) inv.Add(new Item { Id = "batch" + i, ShortName = i.ToString() });
        check(feed.Notices.Count == 3 && feed.Notices[0].Text == "+ 3", "Bursts keep the last three pickups for this bot");
        bot.InventoryController = new InventoryController();
        roster.Refresh(world, 5, lootCamera: camera, lootDistance: 25);
        check(inv.Views.Count == 0 && roster.Bots.Single().Pickups!.Notices.Count == 0, "Replacing a controller removes the old listener and texts");
        roster.StopWatchingLoot();
        check(bot.InventoryController.Views.Count == 0, "Leaving F3 immediately stops collecting pickups");
        roster.Refresh(world, 5, lootCamera: camera, lootDistance: 25);
        world.UnregisterPlayer(bot);
        roster.Refresh(world, 6, lootCamera: camera, lootDistance: 25);
        check(bot.InventoryController.Views.Count == 0, "Despawn releases the listener");
        world.RegisterPlayer(bot);
        roster.Refresh(world, 7, lootCamera: camera, lootDistance: 25);
        roster.Clear();
        check(bot.InventoryController.Views.Count == 0, "Raid teardown releases every listener");
    }
}
