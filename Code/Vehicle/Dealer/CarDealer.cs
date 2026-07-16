using Sandbox.UI;

public sealed class CarDealer : Component, Component.IPressable
{
	const float InteractionDistance = 260.0f;
	const float ParkDistance = 360.0f;
	const int LicensePlateGenerationAttempts = 5000;

	static readonly Dictionary<long, Dictionary<string, OwnedCarInfo>> OwnedCars = new();
	static readonly HashSet<long> LoadedCarOwners = new();
	static readonly HashSet<string> IssuedLicensePlates = new( StringComparer.OrdinalIgnoreCase );
	static readonly Random LicensePlateRandom = new();
	static readonly object LicensePlateLock = new();
	static int NextSpawnPointIndex;
	static readonly Vector3[] SpawnPositions =
	[
		new( -3675.98828f, -5963.51904f, 0.00964355469f ),
		new( -3675.98828f, -5808.64893f, 0.00964355469f )
	];

	protected override void OnStart()
	{
		MakeDealerStatic();
	}

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		return new IPressable.Tooltip( "Bilforhandler", "directions_car", "Tryk E for at handle biler" );
	}

	bool IPressable.CanPress( IPressable.Event e )
	{
		var player = GetPlayer( e.Source.GameObject );
		return player.IsValid() && IsNearDealer( player );
	}

	bool IPressable.Press( IPressable.Event e )
	{
		var player = GetPlayer( e.Source.GameObject );
		if ( !player.IsValid() || player.Network.Owner is null || !IsNearDealer( player ) )
			return false;

		OpenFor( player.Network.Owner );
		return true;
	}

	void OpenFor( Connection connection )
	{
		using ( Rpc.FilterInclude( connection ) )
		{
			OpenClient();
			SyncOwnedCarsClient( GetOwnedPaths( connection ) );
		}
	}

	[Rpc.Broadcast]
	static void OpenClient()
	{
		if ( Application.IsDedicatedServer )
			return;

		CarDealerPopup.Open();
	}

	[Rpc.Broadcast]
	static void SyncOwnedCarsClient( string[] paths )
	{
		if ( Application.IsDedicatedServer )
			return;

		CarDealerPopup.SetOwnedCars( paths );
	}

	[Rpc.Host]
	public static void RequestBuyCar( string path )
	{
		var player = Player.FindForConnection( Rpc.Caller );
		var entry = CarDealerCatalog.Get( path );

		if ( !player.IsValid() || entry is null )
			return;

		if ( !CanUseDealer( player, out _ ) )
		{
			SendNotice( player, "block", Color.Red, "Du er for langt fra bilforhandleren." );
			return;
		}

		var owned = GetOwnedCars( player.Network.Owner );
		if ( owned.ContainsKey( entry.Path ) )
		{
			SendNotice( player, "directions_car", Color.Yellow, "Du ejer allerede den bil." );
			return;
		}

		if ( !player.TryTakeMoney( entry.Price ) )
		{
			SendNotice( player, "block", Color.Red, "Du har ikke nok penge." );
			return;
		}

		owned[entry.Path] = new OwnedCarInfo( entry.Path, GenerateDanishLicensePlate() );
		SaveOwnedCarSql( player.SteamId, owned[entry.Path] );
		SendNotice( player, "$", Color.Green, $"Du købte {entry.Name} for {FormatPrice( entry.Price )}." );
		SyncOwner( player );
	}

	[Rpc.Host]
	public static void RequestSellCar( string path )
	{
		var player = Player.FindForConnection( Rpc.Caller );
		var entry = CarDealerCatalog.Get( path );

		if ( !player.IsValid() || entry is null )
			return;

		if ( !CanUseDealer( player, out _ ) )
		{
			SendNotice( player, "block", Color.Red, "Du er for langt fra bilforhandleren." );
			return;
		}

		var owned = GetOwnedCars( player.Network.Owner );
		if ( !owned.Remove( entry.Path, out var ownedCar ) )
			return;

		if ( !string.IsNullOrWhiteSpace( ownedCar.LicensePlate ) )
			IssuedLicensePlates.Remove( ownedCar.LicensePlate );
		DeleteOwnedCarSql( player.SteamId, entry.Path );

		var refund = Math.Max( 0, (int)(entry.Price * 0.8f) );
		player.GiveMoney( refund );
		SendNotice( player, "$", Color.Green, $"Du solgte {entry.Name} for {FormatPrice( refund )}." );
		SyncOwner( player );
	}

	[Rpc.Host]
	public static async void RequestSpawnOwnedCar( string path )
	{
		var player = Player.FindForConnection( Rpc.Caller );
		var entry = CarDealerCatalog.Get( path );

		if ( !player.IsValid() || entry is null )
			return;

		if ( !GetOwnedCars( player.Network.Owner ).TryGetValue( entry.Path, out var ownedCar ) )
			return;

		if ( !CanUseDealer( player, out var dealer ) )
		{
			SendNotice( player, "block", Color.Red, "Du er for langt fra bilforhandleren." );
			return;
		}

		if ( FindAnyOwnedSpawnedCar( player ).IsValid() )
		{
			SendNotice( player, "directions_car", Color.Yellow, "Den bil er allerede ude. Parker den ved bilforhandleren først." );
			return;
		}

		if ( await SpawnCar( entry, dealer, player, ownedCar.LicensePlate ) )
			SendNotice( player, "directions_car", Color.Green, $"{entry.Name} blev hentet fra garagen." );
	}

	[Rpc.Host]
	public static void RequestParkOwnedCar( string path )
	{
		var player = Player.FindForConnection( Rpc.Caller );
		var entry = CarDealerCatalog.Get( path );

		if ( !player.IsValid() || entry is null )
			return;

		if ( !GetOwnedCars( player.Network.Owner ).ContainsKey( entry.Path ) )
			return;

		if ( !CanUseDealer( player, out var dealer ) )
		{
			SendNotice( player, "block", Color.Red, "Du er for langt fra bilforhandleren." );
			return;
		}

		var car = FindOwnedSpawnedCarNearDealer( player, entry.Path, dealer );
		if ( !car.IsValid() )
		{
			SendNotice( player, "block", Color.Red, "Bilen skal være tættere på bilforhandleren." );
			return;
		}

		car.Destroy();
		SendNotice( player, "directions_car", Color.Green, $"{entry.Name} blev parkeret i garagen." );
	}

	[Rpc.Host]
	public static async void RequestTestDriveCar( string path )
	{
		var player = Player.FindForConnection( Rpc.Caller );
		var entry = CarDealerCatalog.Get( path );

		if ( !player.IsValid() || entry is null )
			return;

		if ( !CanUseDealer( player, out var dealer ) )
		{
			SendNotice( player, "block", Color.Red, "Du er for langt fra bilforhandleren." );
			return;
		}

		if ( await SpawnCar( entry, dealer, player, GenerateDanishLicensePlate( reserve: false ), false ) )
			SendNotice( player, "directions_car", Color.Green, $"Testkører {entry.Name}." );
	}

	static async Task<bool> SpawnCar( CarDealerCatalog.Entry entry, CarDealer dealer, Player player, string licensePlate, bool markAsOwned = true )
	{
		var spawner = new CarSpawner( entry.Path, CarSpawner.SerializeMetadata( "1,1,1,1", licensePlate ) );
		if ( !await spawner.Loading || !spawner.IsReady )
		{
			SendNotice( player, "block", Color.Red, "Bilen kunne ikke indlæses." );
			return false;
		}

		var spawned = await spawner.Spawn( GetSpawnTransform(), player );
		if ( markAsOwned )
			MarkSpawnedCars( spawned, entry.Path, licensePlate );

		return spawned.Count > 0;
	}

	static void MarkSpawnedCars( IReadOnlyList<GameObject> cars, string path, string licensePlate )
	{
		foreach ( var car in cars )
		{
			if ( !car.IsValid() )
				continue;

			var marker = car.GetOrAddComponent<DealerOwnedCar>();
			marker.CarPath = path;
			marker.LicensePlate = licensePlate;
			car.Network.Refresh();
		}
	}

	static global::Transform GetSpawnTransform()
	{
		if ( SpawnPositions.Length == 0 )
			return global::Transform.Zero;

		var index = NextSpawnPointIndex++ % SpawnPositions.Length;
		return new global::Transform( SpawnPositions[index], Rotation.Identity );
	}

	static bool CanUseDealer( Player player, out CarDealer dealer )
	{
		dealer = null;
		if ( !player.IsValid() )
			return false;

		dealer = FindNearestDealer( player.WorldPosition );
		return dealer.IsValid() && player.WorldPosition.Distance( dealer.WorldPosition ) <= InteractionDistance;
	}

	static bool IsNearDealer( Player player )
	{
		return CanUseDealer( player, out _ );
	}

	static CarDealer FindNearestDealer( Vector3 position )
	{
		if ( Game.ActiveScene is null )
			return null;

		return Game.ActiveScene.GetAllComponents<CarDealer>()
			.Where( x => x.IsValid() && !x.GameObject.IsDestroyed )
			.OrderBy( x => x.WorldPosition.DistanceSquared( position ) )
			.FirstOrDefault();
	}

	static GameObject FindOwnedSpawnedCar( Player player, string path )
	{
		if ( Game.ActiveScene is null || !player.IsValid() || player.Network.Owner is null )
			return null;

		return Game.ActiveScene.GetAllComponents<DealerOwnedCar>()
			.Where( x => IsOwnedCarMarker( x, player.Network.Owner, path ) )
			.Select( x => x.GameObject )
			.FirstOrDefault();
	}

	static GameObject FindAnyOwnedSpawnedCar( Player player )
	{
		if ( Game.ActiveScene is null || !player.IsValid() || player.Network.Owner is null )
			return null;

		return Game.ActiveScene.GetAllComponents<DealerOwnedCar>()
			.Where( x => IsOwnedCarMarker( x, player.Network.Owner ) )
			.Select( x => x.GameObject )
			.FirstOrDefault();
	}

	static GameObject FindOwnedSpawnedCarNearDealer( Player player, string path, CarDealer dealer )
	{
		if ( Game.ActiveScene is null || !player.IsValid() || player.Network.Owner is null || !dealer.IsValid() )
			return null;

		return Game.ActiveScene.GetAllComponents<DealerOwnedCar>()
			.Where( x => IsOwnedCarMarker( x, player.Network.Owner, path ) )
			.Select( x => x.GameObject )
			.FirstOrDefault( x => x.IsValid() && x.WorldPosition.Distance( dealer.WorldPosition ) <= ParkDistance );
	}

	static bool IsOwnedCarMarker( DealerOwnedCar marker, Connection owner, string path )
	{
		if ( !marker.IsValid() || marker.GameObject.IsDestroyed )
			return false;

		if ( !string.Equals( marker.CarPath, path, StringComparison.OrdinalIgnoreCase ) )
			return false;

		return IsOwnedCarMarker( marker, owner );
	}

	static bool IsOwnedCarMarker( DealerOwnedCar marker, Connection owner )
	{
		if ( !marker.IsValid() || marker.GameObject.IsDestroyed )
			return false;

		return marker.GameObject.GetComponent<Ownable>()?.Owner == owner;
	}

	static string[] GetOwnedPaths( Connection owner )
	{
		return GetOwnedCars( owner ).Keys.ToArray();
	}

	static Dictionary<string, OwnedCarInfo> GetOwnedCars( Connection owner )
	{
		var steamId = owner?.SteamId.Value ?? 0;
		if ( steamId <= 0 )
			return new Dictionary<string, OwnedCarInfo>( StringComparer.OrdinalIgnoreCase );

		if ( !OwnedCars.TryGetValue( steamId, out var owned ) )
		{
			owned = new Dictionary<string, OwnedCarInfo>( StringComparer.OrdinalIgnoreCase );
			OwnedCars[steamId] = owned;
		}

		LoadOwnedCarsSql( steamId, owned );
		return owned;
	}

	static string GenerateDanishLicensePlate( bool reserve = true )
	{
		lock ( LicensePlateLock )
		{
			for ( var attempt = 0; attempt < LicensePlateGenerationAttempts; attempt++ )
			{
				var plate = CreateDanishLicensePlate();
				if ( reserve )
				{
					if ( TryReserveLicensePlate( plate ) )
						return plate;

					continue;
				}

				if ( !IsLicensePlateInUse( plate ) )
					return plate;
			}

			throw new InvalidOperationException( "Could not generate a unique Danish license plate." );
		}
	}

	static string CreateDanishLicensePlate()
	{
		return $"{RandomLetter()}{RandomLetter()} {RandomDigit()}{RandomDigit()} {RandomDigit()}{RandomDigit()}{RandomDigit()}";
	}

	static bool TryReserveLicensePlate( string plate )
	{
		plate = NormalizeLicensePlate( plate );
		if ( string.IsNullOrWhiteSpace( plate ) || IsLicensePlateInUse( plate ) )
			return false;

		IssuedLicensePlates.Add( plate );
		return true;
	}

	static bool IsLicensePlateInUse( string plate )
	{
		plate = NormalizeLicensePlate( plate );
		if ( string.IsNullOrWhiteSpace( plate ) )
			return false;

		if ( IssuedLicensePlates.Contains( plate ) )
			return true;

		if ( IsLicensePlateInSql( plate ) )
			return true;

		return OwnedCars.Values
			.SelectMany( cars => cars.Values )
			.Any( car => string.Equals( NormalizeLicensePlate( car.LicensePlate ), plate, StringComparison.OrdinalIgnoreCase ) );
	}

	static string NormalizeLicensePlate( string plate )
	{
		return string.IsNullOrWhiteSpace( plate )
			? ""
			: string.Join( " ", plate.Trim().ToUpperInvariant().Split( ' ', StringSplitOptions.RemoveEmptyEntries ) );
	}

	static char RandomLetter()
	{
		return (char)('A' + LicensePlateRandom.Next( 0, 26 ));
	}

	static char RandomDigit()
	{
		return (char)('0' + LicensePlateRandom.Next( 0, 10 ));
	}

	static void SyncOwner( Player player )
	{
		if ( !player.IsValid() || player.Network.Owner is null )
			return;

		using ( Rpc.FilterInclude( player.Network.Owner ) )
		{
			SyncOwnedCarsClient( GetOwnedPaths( player.Network.Owner ) );
		}
	}

	record OwnedCarInfo( string Path, string LicensePlate );

	static void LoadOwnedCarsSql( long steamId, Dictionary<string, OwnedCarInfo> owned )
	{
		if ( steamId <= 0 || LoadedCarOwners.Contains( steamId ) )
			return;

		LoadedCarOwners.Add( steamId );
		if ( !DarkRpDatabase.IsAvailable )
			return;

		try
		{
			var rows = DarkRpDatabase.Query( """
				SELECT car_path, license_plate
				FROM drp_player_cars
				WHERE steam_id = @steam_id;
				""", new Dictionary<string, object>
				{
					["@steam_id"] = steamId
				} );

			foreach ( var row in rows )
			{
				var path = row["car_path"] as string;
				var plate = NormalizeLicensePlate( row["license_plate"] as string );
				if ( string.IsNullOrWhiteSpace( path ) )
					continue;

				owned[path] = new OwnedCarInfo( path, plate );
				if ( !string.IsNullOrWhiteSpace( plate ) )
					IssuedLicensePlates.Add( plate );
			}
		}
		catch ( Exception ex )
		{
			Log.Warning( ex, $"[CarDealer] Failed to load owned cars from SQL for {steamId}." );
		}
	}

	static bool SaveOwnedCarSql( long steamId, OwnedCarInfo car )
	{
		if ( steamId <= 0 || car is null || !DarkRpDatabase.IsAvailable )
			return false;

		try
		{
			DarkRpDatabase.Execute( """
				INSERT INTO drp_player_cars
					(steam_id, car_path, license_plate, created_at, updated_at)
				VALUES
					(@steam_id, @car_path, @license_plate, @now, @now)
				ON DUPLICATE KEY UPDATE
					license_plate = VALUES(license_plate),
					updated_at = VALUES(updated_at);
				""", new Dictionary<string, object>
				{
					["@steam_id"] = steamId,
					["@car_path"] = car.Path,
					["@license_plate"] = NormalizeLicensePlate( car.LicensePlate ),
					["@now"] = DateTime.UtcNow
				} );
			return true;
		}
		catch ( Exception ex )
		{
			Log.Warning( ex, $"[CarDealer] Failed to save owned car '{car.Path}' for {steamId}." );
			return false;
		}
	}

	static bool DeleteOwnedCarSql( long steamId, string path )
	{
		if ( steamId <= 0 || string.IsNullOrWhiteSpace( path ) || !DarkRpDatabase.IsAvailable )
			return false;

		try
		{
			DarkRpDatabase.Execute( """
				DELETE FROM drp_player_cars
				WHERE steam_id = @steam_id AND car_path = @car_path;
				""", new Dictionary<string, object>
				{
					["@steam_id"] = steamId,
					["@car_path"] = path
				} );
			return true;
		}
		catch ( Exception ex )
		{
			Log.Warning( ex, $"[CarDealer] Failed to delete owned car '{path}' for {steamId}." );
			return false;
		}
	}

	static bool IsLicensePlateInSql( string plate )
	{
		if ( string.IsNullOrWhiteSpace( plate ) || !DarkRpDatabase.IsAvailable )
			return false;

		try
		{
			var result = DarkRpDatabase.Scalar( """
				SELECT 1
				FROM drp_player_cars
				WHERE license_plate = @license_plate
				LIMIT 1;
				""", new Dictionary<string, object>
				{
					["@license_plate"] = NormalizeLicensePlate( plate )
				} );

			return result is not null;
		}
		catch ( Exception ex )
		{
			Log.Warning( ex, $"[CarDealer] Failed to check license plate '{plate}' in SQL." );
			return false;
		}
	}

	static void SendNotice( Player player, string icon, Color color, string text )
	{
		if ( player?.Network.Owner is not null )
			Notices.SendNotice( player.Network.Owner, icon, color, text, 3 );
	}

	static string FormatPrice( int amount )
	{
		return $"{amount:n0} kr";
	}

	static Player GetPlayer( GameObject source )
	{
		return source?.Root.GetComponent<Player>();
	}

	void MakeDealerStatic()
	{
		foreach ( var prop in GameObject.Components.GetAll<Prop>( FindMode.EverythingInSelfAndDescendants ) )
		{
			prop.IsStatic = true;
			prop.StartAsleep = true;
		}

		foreach ( var body in GameObject.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) )
		{
			body.Velocity = Vector3.Zero;
			body.AngularVelocity = Vector3.Zero;
			body.MotionEnabled = false;
		}
	}
}
