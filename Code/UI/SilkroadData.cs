namespace Sandbox;

public sealed record SilkroadCategoryItem( string Name, int Count );
public sealed record SilkroadProduct( string Id, string Category, string Name, string Description, int Price, string Icon, string PurchasePath = null, string ImagePath = null );

public static class SilkroadData
{
	public const int Revision = 1;

	static readonly string[] SilkroadWeaponKeys =
	[
		"colt1911",
		"grenade",
		"shotgun",
		"m4a1",
		"sniper"
	];

	public static IReadOnlyList<SilkroadCategoryItem> Categories =>
	[
		new( "Weed", Weed.Count ),
		new( "Medicin", 0 ),
		new( "Meth", 0 ),
		new( "Elektronik", 0 ),
		new( "Vaben", SilkroadWeaponKeys.Length ),
		new( "Digitale goder", 0 ),
		new( "Mad", 0 ),
		new( "Boger", 0 ),
		new( "XXX", 0 ),
		new( "Smykker", 0 ),
		new( "Toj", 0 ),
		new( "Udstyr", 0 ),
		new( "Tjenester", 0 )
	];

	public static readonly IReadOnlyList<SilkroadProduct> Weed =
	[
		new( "weed/pot", "Weed", "Weed Pot", "Genbrugelig potte til diskret dyrkning.", WeedDealerConstants.WeedPotPurchasePrice, "local_florist", WeedDealerConstants.WeedPotPrefab, "UI/silkroad/weed_pot.jpg" ),
		new( "weed/seed", "Weed", "Weed Seed", "Et seed per pottecyklus.", WeedDealerConstants.WeedSeedPurchasePrice, "eco", WeedDealerConstants.WeedSeedShopId, "UI/silkroad/weed_seed.jpg" ),
		new( "weed/watering_can", "Weed", "Watering Can", "Vander en seeded potte, sa planten kan gro.", WeedDealerConstants.WateringCanPurchasePrice, "water_drop", WeedDealerConstants.WateringCanShopId, "UI/silkroad/watering_can.jpg" )
	];

	public static IReadOnlyList<SilkroadProduct> Weapons => WeaponShopCatalog.GetAll()
		.Where( ShouldShowWeaponOnSilkroad )
		.Select( CreateWeaponProduct )
		.ToArray();

	public static IEnumerable<SilkroadProduct> GetProducts( string category )
	{
		if ( string.Equals( category, "Weed", StringComparison.OrdinalIgnoreCase ) )
			return Weed;

		if ( IsWeaponsCategory( category ) )
			return Weapons;

		return [];
	}

	private static bool IsWeaponsCategory( string category )
	{
		return string.Equals( category, "Vaben", StringComparison.OrdinalIgnoreCase )
			|| string.Equals( category, "Våben", StringComparison.OrdinalIgnoreCase )
			|| string.Equals( category, "VÃ¥ben", StringComparison.OrdinalIgnoreCase )
			|| string.Equals( category, "VÃƒÂ¥ben", StringComparison.OrdinalIgnoreCase )
			|| string.Equals( category, "VÃƒÆ’Ã‚Â¥ben", StringComparison.OrdinalIgnoreCase );
	}

	public static SilkroadProduct GetProduct( string id )
	{
		if ( string.IsNullOrWhiteSpace( id ) )
			return null;

		return Weed.Concat( Weapons )
			.FirstOrDefault( x => string.Equals( x.Id, id, StringComparison.OrdinalIgnoreCase ) );
	}

	static SilkroadProduct CreateWeaponProduct( WeaponShopItemDefinition weapon )
	{
		var key = GetWeaponKey( weapon.PrefabPath );

		return new SilkroadProduct(
			$"weapon/{key}",
			"Vaben",
			weapon.Title,
			weapon.Description,
			weapon.Price,
			GetWeaponIcon( key ),
			ImagePath: GetWeaponImagePath( key ) );
	}

	static bool ShouldShowWeaponOnSilkroad( WeaponShopItemDefinition weapon )
	{
		var key = GetWeaponKey( weapon?.PrefabPath );

		foreach ( var weaponKey in SilkroadWeaponKeys )
		{
			if ( string.Equals( key, weaponKey, StringComparison.OrdinalIgnoreCase ) )
				return true;
		}

		return false;
	}

	static string GetWeaponKey( string prefabPath )
	{
		if ( string.IsNullOrWhiteSpace( prefabPath ) )
			return "unknown";

		var withoutExtension = prefabPath.Replace( '\\', '/' );
		var extensionIndex = withoutExtension.LastIndexOf( '.' );
		if ( extensionIndex >= 0 )
			withoutExtension = withoutExtension[..extensionIndex];

		var lastSlash = withoutExtension.LastIndexOf( '/' );
		return lastSlash >= 0 ? withoutExtension[(lastSlash + 1)..] : withoutExtension;
	}

	static string GetWeaponIcon( string key )
	{
		return key switch
		{
			"crowbar" => "construction",
			"grenade" => "radio_button_checked",
			"shotgun" => "view_week",
			"m4a1" => "settings_input_component",
			"sniper" => "center_focus_strong",
			_ => "local_mall"
		};
	}

	static string GetWeaponImagePath( string key )
	{
		return key switch
		{
			"colt1911" => "UI/silkroad/pistol.jpg",
			"grenade" => "UI/silkroad/grenade.jpg",
			"m4a1" => "UI/silkroad/smg.jpg",
			"shotgun" => "UI/silkroad/shotgun.jpg",
			"sniper" => "UI/silkroad/sniper.jpg",
			_ => null
		};
	}
}
