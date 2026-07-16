/// <summary>
/// Local car prefabs shipped under Assets/cars.
/// </summary>
public static class CarCatalog
{
	public record Entry( string Path, string DisplayName );

	static readonly HashSet<string> EnabledCars = new( StringComparer.OrdinalIgnoreCase )
	{
		"cars/ford mustang gt/ford mustang gt.prefab",
		"cars/audi rs7/audi rs7.prefab",
		"cars/mercedes-benz c63/mercedes-benz c63.prefab",
		"cars/lamborghini huracan/lamborghini huracan.prefab",
		"cars/ferrari italia 458/ferrari italia 458.prefab"
	};

	public static List<Entry> All => ResourceLibrary.GetAll<PrefabFile>()
		.Where( x => IsCarPrefabPath( x.ResourcePath ) )
		.Select( x => new Entry( x.ResourcePath, GetDisplayName( x.ResourcePath ) ) )
		.OrderBy( x => x.DisplayName )
		.ToList();

	public static bool IsCarPrefabPath( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) )
			return false;

		var normalized = path.Replace( '\\', '/' ).TrimStart( '/' );
		return normalized.StartsWith( "cars/", StringComparison.OrdinalIgnoreCase )
			&& normalized.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase )
			&& EnabledCars.Contains( normalized );
	}

	public static string GetDisplayName( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) )
			return "Car";

		var file = System.IO.Path.GetFileNameWithoutExtension( path );
		file = file.Replace( '_', ' ' ).Replace( '-', ' ' );

		return string.Join( " ", file.Split( ' ', StringSplitOptions.RemoveEmptyEntries )
			.Select( Capitalize ) );
	}

	static string Capitalize( string value )
	{
		if ( string.IsNullOrWhiteSpace( value ) )
			return value;

		if ( value.Length == 1 )
			return value.ToUpperInvariant();

		return char.ToUpperInvariant( value[0] ) + value[1..];
	}
}
