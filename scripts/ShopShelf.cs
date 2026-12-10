using System;
using System.Linq;
using Godot;

public partial class ShopShelf : Control
{
    internal event Action<int>? PurchaseRequested;
    private ShopCard[] _cards = null!;

    internal event Action<int>? LockRequested;

    public override void _Ready()
    {
        _cards = GetChildren().Cast<ShopCard>().ToArray();
        for (int i = 0; i < _cards.Length; i++)
        {
            int slot = i;
            _cards[i].LockButton.Pressed += () => LockRequested?.Invoke(slot);
            _cards[i].BuyButton.Pressed += () => PurchaseRequested?.Invoke(slot);
        }
    }

    internal void ShowStock(ShopStock stock, int first, Func<Module, bool> canBuy, Func<Module, Module> effectiveDevice,
        RunDifficulty difficulty, BaseCombatStats stats, bool showLocks, bool canShop, Func<GamblerEffect, string> effectHint)
    {
        for (int i = 0; i < _cards.Length; i++)
        {
            var module = stock[first + i]?.Module;
            _cards[i].ShowLock(showLocks, stock.Locked(first + i), canShop);
            _cards[i].ShowOffer(module is null ? null : effectiveDevice(module), module is not null && canBuy(module), stats,
                module is null ? 0 : difficulty.ShelfPrice(module), module?.Effect is { } effect ? effectHint(effect) : "");
        }
    }
}
