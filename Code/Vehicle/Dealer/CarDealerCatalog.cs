public static class CarDealerCatalog
{
	public static IReadOnlyList<Entry> Entries { get; } =
	[
		new( "cars/ford mustang gt/ford mustang gt.prefab", "Ford Mustang GT", 250000 ),
		new( "cars/audi rs7/audi rs7.prefab", "Audi RS7", 450000 ),
		new( "cars/mercedes-benz c63/mercedes-benz c63.prefab", "Mercedes-Benz C63", 550000 ),
		new( "cars/lamborghini huracan/lamborghini huracan.prefab", "Lamborghini Huracan", 1250000 ),
		new( "cars/ferrari italia 458/ferrari italia 458.prefab", "Ferrari 458", 1600000 )
	];

	public static Entry Get( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) )
			return null;

		return Entries.FirstOrDefault( x => string.Equals( x.Path, path, StringComparison.OrdinalIgnoreCase ) );
	}

	public sealed record Entry( string Path, string Name, int Price );
}
