using Sandbox.UI;

namespace Sandbox;

[EditorHandle( Icon = "payments" )]
public sealed class WeedBuyerNpcComponent : Component, Component.IPressable
{
	bool IPressable.CanPress( IPressable.Event e )
	{
		return !Chat.IsOpenLocally && !ReportMenu.IsOpenLocally && !Tablet.IsOpenLocally && !WeedDealerMenu.IsOpen;
	}

	bool IPressable.Press( IPressable.Event e )
	{
		WeedDealerMenu.Open( this );
		return false;
	}

	bool IPressable.Pressing( IPressable.Event e ) => false;
	void IPressable.Release( IPressable.Event e ) { }

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		if ( Chat.IsOpenLocally || ReportMenu.IsOpenLocally || Tablet.IsOpenLocally || WeedDealerMenu.IsOpen )
			return null;

		var bagCount = GetLocalWeedBagCount();
		var price = WeedDealerManager.GetClientPriceForBuyer( GameObject.Id );
		var subtitle = bagCount > 0
			? $"{bagCount} bag{(bagCount == 1 ? "" : "s")} - current price ${price:n0}/bag"
			: $"Current price ${price:n0}/bag - bring bags to sell";

		return new IPressable.Tooltip( "Street Buyer", "payments", subtitle );
	}

	public static int GetLocalWeedBagCountPublic() => GetLocalWeedBagCount();

	private static int GetLocalWeedBagCount()
	{
		return Player.FindLocalPlayer()?
			.GetComponent<PlayerInventory>()?
			.Weapons
			.OfType<WeedBagCarryable>()
			.Sum( weapon => weapon.StackCount ) ?? 0;
	}

	private void SellAllWeed( Player player )
	{
		var soldCount = RemoveBagsFromPlayer( player, int.MaxValue );
		if ( soldCount <= 0 )
		{
			Notices.SendNotice( player.Network.Owner, "block", Color.Red, "You do not have any weed bags to sell.", 3 );
			return;
		}

		var payout = WeedDealerManager.Current?.ApplySaleAndComputePayout( GameObject.Id, soldCount )
			?? soldCount * (int)WeedDealerSettings.BasePrice;

		player.GiveMoney( payout );
		Notices.SendNotice( player.Network.Owner, "payments", Color.Green, $"Sold {soldCount} weed bag{(soldCount == 1 ? "" : "s")} for ${payout:n0}.", 3 );
	}

	private void SellOneWeed( Player player )
	{
		var soldCount = RemoveBagsFromPlayer( player, 1 );
		if ( soldCount <= 0 )
		{
			Notices.SendNotice( player.Network.Owner, "block", Color.Red, "You do not have any weed bags to sell.", 3 );
			return;
		}

		var payout = WeedDealerManager.Current?.ApplySaleAndComputePayout( GameObject.Id, soldCount )
			?? soldCount * (int)WeedDealerSettings.BasePrice;

		player.GiveMoney( payout );
		Notices.SendNotice( player.Network.Owner, "payments", Color.Green, $"Sold 1 weed bag for ${payout:n0}.", 3 );
	}

	private static int RemoveBagsFromPlayer( Player player, int maxBags )
	{
		if ( maxBags <= 0 )
			return 0;

		var inventory = player.GetComponent<PlayerInventory>();
		if ( !inventory.IsValid() )
			return 0;

		var remaining = maxBags;
		var removed = 0;

		foreach ( var bag in inventory.Weapons.OfType<WeedBagCarryable>().ToList() )
		{
			if ( remaining <= 0 )
				break;

			var take = Math.Min( bag.StackCount, remaining );
			if ( take <= 0 )
				continue;

			removed += bag.RemoveUnits( take );
			remaining -= take;
		}

		return removed;
	}

	public static WeedBuyerNpcComponent FindById( Guid gameObjectId )
	{
		return Game.ActiveScene?.GetAllComponents<WeedBuyerNpcComponent>()
			.FirstOrDefault( buyer => buyer.GameObject.Id == gameObjectId );
	}

	[Rpc.Host]
	public static void RequestSellWeed( Guid gameObjectId )
	{
		var buyer = FindById( gameObjectId );
		var player = Player.FindForConnection( Rpc.Caller );
		if ( !buyer.IsValid() || !player.IsValid() )
			return;

		buyer.SellAllWeed( player );
	}

	[Rpc.Host]
	public static void RequestSellOneWeed( Guid gameObjectId )
	{
		var buyer = FindById( gameObjectId );
		var player = Player.FindForConnection( Rpc.Caller );
		if ( !buyer.IsValid() || !player.IsValid() )
			return;

		buyer.SellOneWeed( player );
	}
}
