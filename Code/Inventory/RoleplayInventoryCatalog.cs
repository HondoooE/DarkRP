namespace Sandbox;

public static class RoleplayInventoryCatalog
{
	static readonly Dictionary<string, RoleplayInventoryEntry> Entries = new( StringComparer.OrdinalIgnoreCase );

	static RoleplayInventoryCatalog()
	{
		Register( new RoleplayInventoryEntry
		{
			ItemId = "weed",
			DisplayName = WeedDealerConstants.WeedDisplayName,
			SpawnPrefabPath = WeedDealerConstants.WeedItemPrefab,
			CanUse = true
		} );

		Register( new RoleplayInventoryEntry
		{
			ItemId = "weed_seed",
			DisplayName = "Weed Seed",
			SpawnModelPath = WeedDealerConstants.WeedSeedModelPath,
			CanUse = false
		} );

		Register( new RoleplayInventoryEntry
		{
			ItemId = "watering_can",
			DisplayName = "Watering Can",
			SpawnModelPath = WeedDealerConstants.WateringCanModelPath,
			CanUse = false
		} );

		Register( new RoleplayInventoryEntry { ItemId = "transport_pallet", DisplayName = "Transport-palle" } );
		Register( new RoleplayInventoryEntry { ItemId = "plastic_crate", DisplayName = "Plastikkasse" } );
		Register( new RoleplayInventoryEntry { ItemId = "methylamine", DisplayName = "Methylamin" } );
		Register( new RoleplayInventoryEntry { ItemId = "aluminium", DisplayName = "Aluminium" } );
		Register( new RoleplayInventoryEntry { ItemId = "filter", DisplayName = "Filter" } );
	}

	public static void Register( RoleplayInventoryEntry entry )
	{
		if ( entry is null || string.IsNullOrWhiteSpace( entry.ItemId ) )
			return;

		entry.DisplayName = string.IsNullOrWhiteSpace( entry.DisplayName ) ? entry.ItemId : entry.DisplayName;
		Entries[entry.ItemId] = entry;
	}

	public static RoleplayInventoryEntry Get( string itemId )
	{
		if ( string.IsNullOrWhiteSpace( itemId ) )
			return null;

		if ( Entries.TryGetValue( itemId, out var entry ) )
			return entry;

		return new RoleplayInventoryEntry
		{
			ItemId = itemId,
			DisplayName = FormatUnknownName( itemId )
		};
	}

	public static RoleplayInventoryEntry Merge( RoleplayInventoryEntry item )
	{
		if ( item is null )
			return null;

		var existing = Get( item.ItemId );
		var merged = new RoleplayInventoryEntry
		{
			ItemId = item.ItemId,
			DisplayName = string.IsNullOrWhiteSpace( item.DisplayName ) ? existing?.DisplayName : item.DisplayName,
			Amount = item.Amount,
			SpawnPrefabPath = string.IsNullOrWhiteSpace( item.SpawnPrefabPath ) ? existing?.SpawnPrefabPath : item.SpawnPrefabPath,
			SpawnModelPath = string.IsNullOrWhiteSpace( item.SpawnModelPath ) ? existing?.SpawnModelPath : item.SpawnModelPath,
			CanSpawn = item.CanSpawn && (existing?.CanSpawn ?? true),
			CanUse = item.CanUse || (existing?.CanUse ?? false),
			CanQuickSpawn = item.CanQuickSpawn && (existing?.CanQuickSpawn ?? true)
		};

		Register( merged );
		return merged;
	}

	static string FormatUnknownName( string itemId )
	{
		var words = itemId.Replace( '-', '_' ).Split( '_', StringSplitOptions.RemoveEmptyEntries );
		return string.Join( " ", words.Select( word => char.ToUpperInvariant( word[0] ) + word[1..] ) );
	}
}
