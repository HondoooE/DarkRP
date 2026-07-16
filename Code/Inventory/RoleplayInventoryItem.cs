namespace Sandbox;

public sealed class RoleplayInventoryItem : Component, Component.IPressable
{
	[Property] public string ItemId { get; set; }
	[Property] public string DisplayName { get; set; }
	[Property, MinMax( 1, 999 )] public int Amount { get; set; } = 1;
	[Property] public string SpawnPrefabPath { get; set; }
	[Property] public string SpawnModelPath { get; set; }
	[Property] public bool CanSpawn { get; set; } = true;
	[Property] public bool CanUse { get; set; }
	[Property] public bool CanQuickSpawn { get; set; } = true;

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		var entry = GetEntry();
		return new IPressable.Tooltip( "Pick up", "inventory_2", $"{entry.DisplayName.ToUpper()} x{entry.Amount}" );
	}

	bool IPressable.CanPress( IPressable.Event e )
	{
		var player = e.Source.IsValid() ? e.Source.GameObject.Root.GetComponent<Player>() : null;
		return Amount > 0
			&& !string.IsNullOrWhiteSpace( GetEntry().ItemId )
			&& player.IsValid()
			&& player.CanInteractWithPressable( this );
	}

	bool IPressable.Press( IPressable.Event e )
	{
		if ( !((Component.IPressable)this).CanPress( e ) )
			return false;

		RequestPickup( e.Source.GameObject );
		return true;
	}

	bool IPressable.Pressing( IPressable.Event e ) => false;
	void IPressable.Release( IPressable.Event e ) { }

	[Rpc.Host]
	void RequestPickup( GameObject presserObject )
	{
		if ( GameObject.IsDestroyed || !presserObject.IsValid() )
			return;

		var player = presserObject.Root.GetComponent<Player>();
		if ( !player.IsValid() )
			return;

		var inventory = player.GetComponent<RoleplayInventory>();
		if ( !inventory.IsValid() )
			return;

		if ( inventory.AddItem( GetEntry() ) )
		{
			PlayPickupEffects();
			GameObject.Destroy();
		}
	}

	public bool TryPickupForPlayer( Player player )
	{
		if ( !Networking.IsHost || GameObject.IsDestroyed || !player.IsValid() )
			return false;

		var inventory = player.GetComponent<RoleplayInventory>();
		if ( !inventory.IsValid() )
			return false;

		if ( !inventory.AddItem( GetEntry() ) )
			return false;

		PlayPickupEffects();
		GameObject.Destroy();
		return true;
	}

	[Rpc.Broadcast]
	void PlayPickupEffects()
	{
		if ( Application.IsDedicatedServer )
			return;

		Sound.Play( "sounds/ui/ui.spawn.sound", WorldPosition );
	}

	RoleplayInventoryEntry GetEntry()
	{
		var id = string.IsNullOrWhiteSpace( ItemId ) ? GameObject.Name : ItemId;
		return RoleplayInventoryCatalog.Merge( new RoleplayInventoryEntry
		{
			ItemId = id,
			DisplayName = DisplayName,
			Amount = Math.Max( 1, Amount ),
			SpawnPrefabPath = SpawnPrefabPath,
			SpawnModelPath = SpawnModelPath,
			CanSpawn = CanSpawn,
			CanUse = CanUse,
			CanQuickSpawn = CanQuickSpawn
		} );
	}
}
