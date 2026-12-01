using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace Horizon;

internal sealed class LootCameraRange
{
    internal Camera? Camera;
    internal float Metres;

    internal bool Contains(Player bot) => Camera != null && bot != null &&
        (bot.Position - Camera.transform.position).sqrMagnitude <= Metres * Metres;
}

// EFT dispatches completed inventory transfers to the views of the item owner.
// Registering a view does not enumerate or replay the bot's starting equipment.
internal sealed class BotLootPickups : IAddHandler, IRemoveHandler
{
    internal const float Lifetime = 3f;
    internal readonly InventoryController Controller;
    internal readonly List<(float Started, string Text)> Notices = new(3);
    private readonly List<(string Id, float Until)> _recent = new();
    private readonly Player _bot;
    private readonly LootCameraRange _range;

    internal BotLootPickups(Player bot, InventoryController controller, LootCameraRange range)
    {
        _bot = bot;
        _range = range;
        Controller = controller;
        controller.RegisterView(this);
    }

    public void OnItemAdded(AddItemEventArgs e)
    {
        if (e.Status != CommandStatus.Succeed || e.Item is null or Ammo || e.To?.Container?.ID == "cartridges") return;
        float now = Time.unscaledTime;
        if (!_range.Contains(_bot) || Remember(e.Item.Id, now, .25f)) return;
        string name = BotNames.Plain(e.Item.LocalizedShortName() ?? "");
        if (string.IsNullOrWhiteSpace(name)) return;
        int count = e.Item.StackObjectsCount;
        if (Notices.Count == 3) Notices.RemoveAt(0);
        Notices.Add((now, count > 1 ? $"+ {name} ×{count}" : "+ " + name));
    }

    public void OnItemRemoved(RemoveItemEventArgs e)
    {
        if (e.Status == CommandStatus.Succeed && e.Item != null && e.Item is not Ammo && _range.Contains(_bot))
            Remember(e.Item.Id, Time.unscaledTime, 6f);
    }

    // A transfer between the bot's own slots reports a removal then an addition.
    // Reloads can keep a magazine out of its slot for several seconds.
    private bool Remember(string id, float now, float duration)
    {
        bool seen = false;
        for (int i = _recent.Count - 1; i >= 0; i--)
        {
            var entry = _recent[i];
            if (entry.Until <= now) _recent.RemoveAt(i);
            else if (entry.Id == id) { seen = true; _recent.RemoveAt(i); }
        }
        if (_recent.Count >= 64) _recent.RemoveAt(0);
        _recent.Add((id, now + duration));
        return seen;
    }

    internal bool HasVisibleText(float now) =>
        Notices.Count > 0 && now - Notices[Notices.Count - 1].Started < Lifetime && _range.Contains(_bot);
}
