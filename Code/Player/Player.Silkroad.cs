using Sandbox.UI;

public sealed partial class Player
{
	[Rpc.Host]
	public void RequestBuySilkroadProduct( string productId, int quantity )
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		var product = Sandbox.SilkroadData.GetProduct( productId );
		if ( product is null || string.IsNullOrWhiteSpace( product.PurchasePath ) )
			return;

		quantity = Math.Clamp( quantity, 1, 50 );

		if ( !MiscShopCatalog.CanPlayerBuy( this, product.PurchasePath, out var restrictionReason ) )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, restrictionReason, 3 );
			return;
		}

		if ( string.Equals( product.PurchasePath, Sandbox.WeedDealerConstants.WeedPotPrefab, StringComparison.OrdinalIgnoreCase )
			&& Sandbox.WeedPotComponent.CountOwned( Network.Owner ) + quantity > Sandbox.WeedPotComponent.MaxOwnedPerPlayer )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, $"You can only own {Sandbox.WeedPotComponent.MaxOwnedPerPlayer} weed pots.", 3 );
			return;
		}

		var totalPrice = Math.Max( 0, product.Price ) * quantity;
		if ( !TryTakeMoney( totalPrice ) )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "You don't have enough money.", 3 );
			return;
		}

		var spawned = 0;
		for ( var i = 0; i < quantity; i++ )
		{
			if ( TrySpawnSilkroadProduct( product.PurchasePath ) )
			{
				spawned++;
				continue;
			}

			break;
		}

		if ( spawned < quantity )
		{
			GiveMoney( product.Price * (quantity - spawned) );
		}

		if ( spawned <= 0 )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Unable to place that item right now.", 3 );
			return;
		}

		var message = spawned == quantity
			? $"Order delivered: {spawned}x {product.Name}."
			: $"Partially delivered: {spawned}x {product.Name}.";
		Notices.SendNotice( Network.Owner, "shopping_bag", Color.Green, message, 4 );
	}

	private bool TrySpawnSilkroadProduct( string purchasePath )
	{
		if ( string.Equals( purchasePath, Sandbox.WeedDealerConstants.WeedPotPrefab, StringComparison.OrdinalIgnoreCase ) )
			return Sandbox.WeedPotComponent.TrySpawn( this );

		if ( string.Equals( purchasePath, Sandbox.WeedDealerConstants.WeedSeedShopId, StringComparison.OrdinalIgnoreCase ) )
			return Sandbox.WeedGrowSupplyComponent.TrySpawn( this, Sandbox.WeedGrowSupplyType.Seed );

		if ( string.Equals( purchasePath, Sandbox.WeedDealerConstants.WateringCanShopId, StringComparison.OrdinalIgnoreCase ) )
			return Sandbox.WeedGrowSupplyComponent.TrySpawn( this, Sandbox.WeedGrowSupplyType.WateringCan );

		return false;
	}
}
