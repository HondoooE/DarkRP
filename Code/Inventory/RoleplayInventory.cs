namespace Sandbox;

public sealed class RoleplayInventory : Component
{
	const float SpawnDistance = 64f;

	[RequireComponent] public Player Player { get; set; }
	[Sync( SyncFlags.FromHost )] public NetDictionary<string, int> Items { get; set; } = new();
	[Sync( SyncFlags.FromHost )] public string QuickSpawnItemId { get; set; }

	public IReadOnlyList<RoleplayInventoryEntry> Entries => Items
		.Where( pair => pair.Value > 0 )
		.Select( pair =>
		{
			var entry = RoleplayInventoryCatalog.Get( pair.Key );
			return new RoleplayInventoryEntry
			{
				ItemId = entry.ItemId,
				DisplayName = entry.DisplayName,
				Amount = pair.Value,
				SpawnPrefabPath = entry.SpawnPrefabPath,
				SpawnModelPath = entry.SpawnModelPath,
				CanSpawn = entry.CanSpawn,
				CanUse = entry.CanUse,
				CanQuickSpawn = entry.CanQuickSpawn
			};
		} )
		.OrderBy( x => x.DisplayName )
		.ToList();

	protected override void OnStart()
	{
		RoleplayInventoryPanel.Ensure( Scene );
	}

	public bool AddItem( RoleplayInventoryEntry item )
	{
		if ( !Networking.IsHost )
			return false;

		item = RoleplayInventoryCatalog.Merge( item );
		if ( item is null || item.Amount <= 0 )
			return false;

		Items[item.ItemId] = Math.Max( 0, Items.GetValueOrDefault( item.ItemId ) ) + item.Amount;
		if ( string.IsNullOrWhiteSpace( QuickSpawnItemId ) )
			QuickSpawnItemId = item.ItemId;

		NotifyChanged();
		return true;
	}

	bool RemoveItem( string itemId, int amount = 1 )
	{
		if ( !Networking.IsHost || string.IsNullOrWhiteSpace( itemId ) || amount <= 0 )
			return false;

		var current = Items.GetValueOrDefault( itemId );
		if ( current < amount )
			return false;

		var remaining = current - amount;
		if ( remaining <= 0 )
			Items.Remove( itemId );
		else
			Items[itemId] = remaining;

		NotifyChanged();
		return true;
	}

	public void RequestQuickSpawn()
	{
		if ( !Networking.IsHost )
		{
			HostQuickSpawn();
			return;
		}

		if ( string.IsNullOrWhiteSpace( QuickSpawnItemId ) || Items.GetValueOrDefault( QuickSpawnItemId ) <= 0 )
		{
			QuickSpawnItemId = Entries.FirstOrDefault( x => x.CanQuickSpawn )?.ItemId;
		}

		if ( !string.IsNullOrWhiteSpace( QuickSpawnItemId ) )
			SpawnItem( QuickSpawnItemId );
	}

	public void RequestSetQuickSpawnItem( string itemId )
	{
		if ( !Networking.IsHost )
		{
			HostSetQuickSpawnItem( itemId );
			return;
		}

		if ( string.IsNullOrWhiteSpace( itemId ) || Items.GetValueOrDefault( itemId ) <= 0 )
			return;

		var entry = RoleplayInventoryCatalog.Get( itemId );
		if ( entry is null || !entry.CanQuickSpawn )
			return;

		QuickSpawnItemId = itemId;
		NotifyChanged();
	}

	public void RequestPocketTarget( Guid targetId )
	{
		if ( !Networking.IsHost )
		{
			HostPocketTarget( targetId );
			return;
		}

		var target = FindObjectById( targetId );
		if ( !target.IsValid() )
			return;

		if ( !CanReachTarget( target ) )
			return;

		if ( TryStoreTarget( target ) )
			SendNotice( "inventory_2", Color.Green, "Item stored." );
	}

	public void RequestPocketLook()
	{
		if ( !Networking.IsHost )
		{
			HostPocketLook();
			return;
		}

		var target = TracePocketTarget();
		if ( !target.IsValid() )
		{
			SendNotice( "block", Color.Orange, "No pocketable item in range." );
			return;
		}

		if ( TryStoreTarget( target ) )
			SendNotice( "inventory_2", Color.Green, "Item stored." );
		else
			SendNotice( "block", Color.Orange, "That item cannot be stored." );
	}

	public void RequestSpawnItem( string itemId )
	{
		if ( !Networking.IsHost )
		{
			HostSpawnItem( itemId );
			return;
		}

		SpawnItem( itemId );
	}

	public void RequestUseItem( string itemId )
	{
		if ( !Networking.IsHost )
		{
			HostUseItem( itemId );
			return;
		}

		UseItem( itemId );
	}

	public void RequestDeleteItem( string itemId )
	{
		if ( !Networking.IsHost )
		{
			HostDeleteItem( itemId );
			return;
		}

		if ( RemoveItem( itemId ) )
			SendNotice( "delete", Color.Orange, "Item deleted." );
	}

	bool SpawnItem( string itemId )
	{
		var entry = RoleplayInventoryCatalog.Get( itemId );
		if ( entry is null || !entry.CanSpawn || !RemoveItem( itemId ) )
			return false;

		var spawned = SpawnWorldItem( entry );
		if ( !spawned )
		{
			AddItem( new RoleplayInventoryEntry { ItemId = itemId, Amount = 1 } );
			return false;
		}

		return true;
	}

	bool UseItem( string itemId )
	{
		var entry = RoleplayInventoryCatalog.Get( itemId );
		if ( entry is null || !entry.CanUse )
			return false;

		if ( itemId.Equals( "weed", StringComparison.OrdinalIgnoreCase ) )
		{
			var weaponInventory = Player.GetComponent<PlayerInventory>();
			if ( !weaponInventory.IsValid() || !RemoveItem( itemId ) )
				return false;

			if ( !weaponInventory.Pickup( WeedDealerConstants.WeedWeaponPrefab ) )
			{
				AddItem( new RoleplayInventoryEntry { ItemId = itemId, Amount = 1 } );
				return false;
			}

			return true;
		}

		if ( itemId.Equals( "weed_seed", StringComparison.OrdinalIgnoreCase ) )
			return UseSupply( itemId, WeedGrowSupplyType.Seed );

		if ( itemId.Equals( "watering_can", StringComparison.OrdinalIgnoreCase ) )
			return UseSupply( itemId, WeedGrowSupplyType.WateringCan );

		if ( itemId.StartsWith( "weapon:", StringComparison.OrdinalIgnoreCase ) )
			return UseCarryableItem( itemId, entry );

		return false;
	}

	bool UseCarryableItem( string itemId, RoleplayInventoryEntry entry )
	{
		if ( string.IsNullOrWhiteSpace( entry.SpawnPrefabPath ) )
			return false;

		var weaponInventory = Player.GetComponent<PlayerInventory>();
		if ( !weaponInventory.IsValid() || !RemoveItem( itemId ) )
			return false;

		if ( weaponInventory.Pickup( entry.SpawnPrefabPath ) )
			return true;

		AddItem( new RoleplayInventoryEntry
		{
			ItemId = itemId,
			DisplayName = entry.DisplayName,
			Amount = 1,
			SpawnPrefabPath = entry.SpawnPrefabPath,
			SpawnModelPath = entry.SpawnModelPath,
			CanUse = true
		} );
		return false;
	}

	bool UseSupply( string itemId, WeedGrowSupplyType supplyType )
	{
		if ( !RemoveItem( itemId ) )
			return false;

		if ( WeedGrowSupplyComponent.TrySpawn( Player, supplyType ) )
			return true;

		AddItem( new RoleplayInventoryEntry { ItemId = itemId, Amount = 1 } );
		return false;
	}

	bool SpawnWorldItem( RoleplayInventoryEntry entry )
	{
		if ( entry.ItemId.Equals( "weed_seed", StringComparison.OrdinalIgnoreCase ) )
			return WeedGrowSupplyComponent.TrySpawn( Player, WeedGrowSupplyType.Seed );

		if ( entry.ItemId.Equals( "watering_can", StringComparison.OrdinalIgnoreCase ) )
			return WeedGrowSupplyComponent.TrySpawn( Player, WeedGrowSupplyType.WateringCan );

		if ( !string.IsNullOrWhiteSpace( entry.SpawnPrefabPath ) )
			return SpawnPrefab( entry.SpawnPrefabPath );

		return SpawnSimpleModelItem( entry );
	}

	bool SpawnPrefab( string prefabPath )
	{
		var prefab = GameObject.GetPrefab( prefabPath );
		if ( prefab is null )
			return false;

		var spawned = prefab.Clone( new CloneConfig
		{
			Transform = GetDropTransform(),
			StartEnabled = true
		} );

		FinalizeDroppedObject( spawned );
		return true;
	}

	bool SpawnSimpleModelItem( RoleplayInventoryEntry entry )
	{
		var dropped = new GameObject( true, entry.ItemId );
		dropped.WorldTransform = GetDropTransform();
		dropped.Tags.Add( "removable", "grab" );

		var item = dropped.AddComponent<RoleplayInventoryItem>();
		item.ItemId = entry.ItemId;
		item.DisplayName = entry.DisplayName;
		item.Amount = 1;
		item.SpawnModelPath = entry.SpawnModelPath;
		item.SpawnPrefabPath = entry.SpawnPrefabPath;

		var renderer = dropped.AddComponent<ModelRenderer>();
		renderer.Model = LoadModel( string.IsNullOrWhiteSpace( entry.SpawnModelPath ) ? "models/citizen_props/crate01.vmdl" : entry.SpawnModelPath );

		var collider = dropped.AddComponent<BoxCollider>();
		collider.Scale = new Vector3( 22f, 22f, 22f );

		var body = dropped.AddComponent<Rigidbody>();
		body.MassOverride = 8f;

		FinalizeDroppedObject( dropped );
		return true;
	}

	void FinalizeDroppedObject( GameObject dropped )
	{
		Ownable.Set( dropped, Player.Network.Owner );
		dropped.NetworkSpawn();

		if ( dropped.GetComponent<Rigidbody>() is { } rb )
		{
			rb.Velocity = Player.Controller.Velocity + Player.EyeTransform.Forward * 170f + Vector3.Up * 80f;
			rb.AngularVelocity = Vector3.Random * 8f;
		}
	}

	Transform GetDropTransform()
	{
		return new Transform( Player.EyeTransform.Position + Player.EyeTransform.Forward * SpawnDistance, Rotation.Random );
	}

	static Model LoadModel( string modelPath )
	{
		var model = Model.Load( modelPath );
		return model ?? Model.Load( $"{modelPath}.vmdl" );
	}

	void NotifyChanged()
	{
		if ( !Player.IsValid() || Player.Network.Owner is null )
			return;

		using ( Rpc.FilterInclude( Player.Network.Owner ) )
			ClientInventoryChanged();
	}

	[Rpc.Owner]
	void ClientInventoryChanged()
	{
		RoleplayInventoryPanel.NotifyInventoryChanged();
	}

	void SendNotice( string icon, Color color, string text )
	{
		if ( Player.Network.Owner is not null )
			Sandbox.UI.Notices.SendNotice( Player.Network.Owner, icon, color, text, 2f );
	}

	bool TryStoreTarget( GameObject target )
	{
		target = ResolvePickupRoot( target );
		if ( !target.IsValid() || target == Player.GameObject || target.Root == Player.GameObject )
			return false;

		var roleplayItem = target.GetComponentInParent<RoleplayInventoryItem>();
		if ( roleplayItem.IsValid() )
			return roleplayItem.TryPickupForPlayer( Player );

		var supply = target.GetComponentInParent<WeedGrowSupplyComponent>();
		if ( supply.IsValid() )
			return supply.TryPickupForPlayer( Player );

		var carryable = target.GetComponentInParent<BaseCarryable>();
		if ( carryable.IsValid() && !carryable.HasOwner )
		{
			var prefabPath = ResolveWeaponPrefabPath( carryable );
			if ( string.IsNullOrWhiteSpace( prefabPath ) )
				return false;

			if ( AddItem( new RoleplayInventoryEntry
			{
				ItemId = $"weapon:{prefabPath}",
				DisplayName = carryable.DisplayName,
				Amount = 1,
				SpawnPrefabPath = prefabPath,
				CanUse = true
			} ) )
			{
				carryable.GameObject.Destroy();
				return true;
			}
		}

		return false;
	}

	string ResolveWeaponPrefabPath( BaseCarryable carryable )
	{
		if ( !carryable.IsValid() )
			return null;

		if ( !string.IsNullOrWhiteSpace( carryable.GameObject.PrefabInstanceSource ) )
			return carryable.GameObject.PrefabInstanceSource;

		if ( carryable.ItemPrefab.IsValid() )
		{
			if ( !string.IsNullOrWhiteSpace( carryable.ItemPrefab.PrefabInstanceSource ) )
				return carryable.ItemPrefab.PrefabInstanceSource;
		}

		return null;
	}

	GameObject ResolvePickupRoot( GameObject target )
	{
		if ( !target.IsValid() )
			return null;

		var roleplayItem = target.GetComponentInParent<RoleplayInventoryItem>();
		if ( roleplayItem.IsValid() )
			return roleplayItem.GameObject;

		var supply = target.GetComponentInParent<WeedGrowSupplyComponent>();
		if ( supply.IsValid() )
			return supply.GameObject;

		var carryable = target.GetComponentInParent<BaseCarryable>();
		if ( carryable.IsValid() )
			return carryable.GameObject;

		return target.Root;
	}

	bool CanReachTarget( GameObject target )
	{
		var targetRoot = ResolvePickupRoot( target );
		if ( !targetRoot.IsValid() )
			return false;

		var eyes = Player.EyeTransform;
		var targetPosition = targetRoot.WorldPosition;
		var distance = eyes.Position.Distance( targetPosition );
		if ( distance > 220f )
			return false;

		var direction = (targetPosition - eyes.Position).Normal;
		if ( eyes.Forward.Dot( direction ) < 0.55f )
			return false;

		return true;
	}

	GameObject TracePocketTarget()
	{
		var eyes = Player.EyeTransform;
		var traceBuilder = Scene.Trace.Ray( eyes.Position, eyes.Position + eyes.Forward * 190f )
			.IgnoreGameObjectHierarchy( Player.GameObject )
			.WithoutTags( "playercontroller", "player" )
			.UseHitboxes();

		var trace = traceBuilder.Run();
		if ( !trace.GameObject.IsValid() )
			trace = traceBuilder.Radius( 12f ).Run();

		return ResolvePickupRoot( trace.GameObject );
	}

	GameObject FindObjectById( Guid targetId )
	{
		return Scene.GetAllObjects( true ).FirstOrDefault( x => x.Id == targetId );
	}

	[Rpc.Host]
	void HostSpawnItem( string itemId )
	{
		if ( Rpc.Caller != Player.Network.Owner )
			return;

		SpawnItem( itemId );
	}

	[Rpc.Host]
	void HostUseItem( string itemId )
	{
		if ( Rpc.Caller != Player.Network.Owner )
			return;

		UseItem( itemId );
	}

	[Rpc.Host]
	void HostDeleteItem( string itemId )
	{
		if ( Rpc.Caller != Player.Network.Owner )
			return;

		RequestDeleteItem( itemId );
	}

	[Rpc.Host]
	void HostQuickSpawn()
	{
		if ( Rpc.Caller != Player.Network.Owner )
			return;

		RequestQuickSpawn();
	}

	[Rpc.Host]
	void HostSetQuickSpawnItem( string itemId )
	{
		if ( Rpc.Caller != Player.Network.Owner )
			return;

		RequestSetQuickSpawnItem( itemId );
	}

	[Rpc.Host]
	void HostPocketTarget( Guid targetId )
	{
		if ( Rpc.Caller != Player.Network.Owner )
			return;

		RequestPocketTarget( targetId );
	}

	[Rpc.Host]
	void HostPocketLook()
	{
		if ( Rpc.Caller != Player.Network.Owner )
			return;

		RequestPocketLook();
	}
}
