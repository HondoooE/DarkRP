namespace Sandbox;

public enum WeedGrowSupplyType
{
	Seed,
	WateringCan
}

public sealed class WeedGrowSupplyComponent : Component, Component.ICollisionListener, Component.IPressable
{
	[Sync] public WeedGrowSupplyType SupplyType { get; set; }
	[Sync] public long OwnerSteamId { get; set; }

	private bool consumed;

	public string DisplayName => SupplyType == WeedGrowSupplyType.Seed ? "Weed Seed" : "Watering Can";

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		return new IPressable.Tooltip( "Pick up", SupplyType == WeedGrowSupplyType.Seed ? "eco" : "water_drop", DisplayName.ToUpper() );
	}

	bool IPressable.CanPress( IPressable.Event e )
	{
		var player = e.Source.IsValid() ? e.Source.GameObject.Root.GetComponent<Player>() : null;
		return player.IsValid() && player.CanInteractWithPressable( this );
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
		if ( consumed || !presserObject.IsValid() )
			return;

		var player = presserObject.Root.GetComponent<Player>();
		var inventory = player?.GetComponent<RoleplayInventory>();
		if ( !player.IsValid() || !inventory.IsValid() )
			return;

		var itemId = SupplyType == WeedGrowSupplyType.Seed ? "weed_seed" : "watering_can";
		if ( inventory.AddItem( new RoleplayInventoryEntry
		{
			ItemId = itemId,
			DisplayName = DisplayName,
			Amount = 1,
			SpawnModelPath = SupplyType == WeedGrowSupplyType.Seed
				? WeedDealerConstants.WeedSeedModelPath
				: WeedDealerConstants.WateringCanModelPath
		} ) )
		{
			consumed = true;
			GameObject.Destroy();
		}
	}

	public bool TryPickupForPlayer( Player player )
	{
		if ( !Networking.IsHost || consumed || !player.IsValid() )
			return false;

		var inventory = player.GetComponent<RoleplayInventory>();
		if ( !inventory.IsValid() )
			return false;

		var itemId = SupplyType == WeedGrowSupplyType.Seed ? "weed_seed" : "watering_can";
		if ( !inventory.AddItem( new RoleplayInventoryEntry
		{
			ItemId = itemId,
			DisplayName = DisplayName,
			Amount = 1,
			SpawnModelPath = SupplyType == WeedGrowSupplyType.Seed
				? WeedDealerConstants.WeedSeedModelPath
				: WeedDealerConstants.WateringCanModelPath
		} ) )
		{
			return false;
		}

		consumed = true;
		GameObject.Destroy();
		return true;
	}

	void ICollisionListener.OnCollisionStart( Collision collision )
	{
		if ( !Networking.IsHost || consumed )
			return;

		var pot = collision.Other.GameObject.GetComponentInParent<WeedPotComponent>();
		if ( !pot.IsValid() )
			return;

		if ( pot.TryUseSupply( this ) )
		{
			consumed = true;
			GameObject.Destroy();
		}
	}

	public static bool TrySpawn( Player owner, WeedGrowSupplyType supplyType )
	{
		if ( !Networking.IsHost || !owner.IsValid() )
			return false;

		var modelPath = supplyType == WeedGrowSupplyType.Seed
			? WeedDealerConstants.WeedSeedModelPath
			: WeedDealerConstants.WateringCanModelPath;

		var dropPosition = owner.EyeTransform.Position + owner.EyeTransform.Forward * 56f;
		var dropVelocity = owner.EyeTransform.Forward * 170f + Vector3.Up * 80f;

		var dropped = new GameObject( true, supplyType == WeedGrowSupplyType.Seed ? "weed_seed" : "watering_can" );
		dropped.WorldTransform = new Transform( dropPosition, Rotation.Random );
		dropped.Tags.Add( "removable", "grab" );

		var supply = dropped.AddComponent<WeedGrowSupplyComponent>();
		supply.SupplyType = supplyType;
		supply.OwnerSteamId = owner.SteamId;

		var model = LoadModel( modelPath );
		var renderer = dropped.AddComponent<ModelRenderer>();
		renderer.Model = model;

		var collider = dropped.AddComponent<BoxCollider>();
		collider.Scale = supplyType == WeedGrowSupplyType.Seed
			? new Vector3( 10f, 10f, 10f )
			: new Vector3( 18f, 12f, 22f );
		collider.Center = Vector3.Zero;

		var body = dropped.AddComponent<Rigidbody>();
		body.MassOverride = supplyType == WeedGrowSupplyType.Seed ? 2f : 8f;
		body.CollisionEventsEnabled = true;

		Ownable.Set( dropped, owner.Network.Owner );
		dropped.NetworkSpawn();

		body.Velocity = owner.Controller.Velocity + dropVelocity;
		body.AngularVelocity = Vector3.Random * 8f;

		return true;
	}

	private static Model LoadModel( string modelPath )
	{
		var model = Model.Load( modelPath );
		return model ?? Model.Load( $"{modelPath}.vmdl" );
	}
}
