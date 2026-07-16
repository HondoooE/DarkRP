using Sandbox.UI;

public sealed class Lawboard : Component, Component.IPressable
{
	public const string PrefabPath = "entities/misc/lawboard.prefab";
	public const int MaxOwnedPerPlayer = 1;

	static readonly Dictionary<string, BBox> CachedBounds = new();

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		var laws = CityLawManager.Current?.Laws;
		var description = laws is { Count: > 0 }
			? $"{laws.Count} city law{(laws.Count == 1 ? "" : "s")} posted."
			: "No city laws posted.";

		return new IPressable.Tooltip( "City Laws", "gavel", description );
	}

	bool IPressable.CanPress( IPressable.Event e ) => false;
	bool IPressable.Press( IPressable.Event e ) => false;

	public static int CountOwned( Connection owner )
	{
		if ( owner is null || Game.ActiveScene is null )
			return 0;

		return Game.ActiveScene.GetAllComponents<Lawboard>()
			.Count( x => x.IsValid() && x.GameObject.GetComponent<Ownable>()?.Owner == owner );
	}

	public static int DestroyOwned( Connection owner )
	{
		if ( !Networking.IsHost || owner is null || Game.ActiveScene is null )
			return 0;

		var ownedLawboards = Game.ActiveScene.GetAllComponents<Lawboard>()
			.Where( x => x.IsValid() && x.GameObject.GetComponent<Ownable>()?.Owner == owner )
			.ToArray();

		foreach ( var lawboard in ownedLawboards )
		{
			lawboard.GameObject.Destroy();
		}

		return ownedLawboards.Length;
	}

	public static bool TrySpawn( Player owner )
	{
		if ( !Networking.IsHost || !owner.IsValid() )
			return false;

		CityLawManager.Ensure( Game.ActiveScene );

		var prefab = GameObject.GetPrefab( PrefabPath );
		if ( prefab is null )
		{
			Log.Warning( $"Prefab not found: {PrefabPath}" );
			return false;
		}

		var bounds = GetSpawnBounds( prefab );
		var eyes = owner.EyeTransform;
		var trace = Game.SceneTrace.Ray( eyes.Position, eyes.Position + eyes.Forward * 200.0f )
			.IgnoreGameObject( owner.GameObject )
			.WithoutTags( "player" )
			.Run();

		var up = trace.Normal.Length.AlmostEqual( 0.0f ) ? Vector3.Up : trace.Normal;
		var backward = -eyes.Forward;
		var right = Vector3.Cross( up, backward ).Normal;
		var forward = Vector3.Cross( right, up ).Normal;

		if ( forward.Length.AlmostEqual( 0.0f ) )
			forward = owner.WorldRotation.Forward.WithZ( 0 ).Normal;

		var spawnTransform = new Transform( trace.EndPosition, Rotation.LookAt( forward, up ) );
		spawnTransform.Position += spawnTransform.Up * -bounds.Mins.z;
		spawnTransform.Rotation *= Rotation.FromYaw( GetYawCorrection( bounds ) );

		var lawboardObject = prefab.Clone( new CloneConfig
		{
			Transform = spawnTransform,
			StartEnabled = false
		} );

		var lawboard = lawboardObject.GetComponent<Lawboard>( true );
		if ( !lawboard.IsValid() )
		{
			lawboardObject.Destroy();
			return false;
		}

		lawboardObject.Tags.Add( "removable" );
		Ownable.Set( lawboardObject, owner.Network.Owner );
		lawboardObject.NetworkSpawn();

		if ( lawboardObject.GetComponent<Rigidbody>() is { } rb )
		{
			rb.Velocity = owner.Controller.Velocity;
		}

		return true;
	}

	static BBox GetSpawnBounds( GameObject prefab )
	{
		var resourcePath = prefab.PrefabInstanceSource ?? PrefabPath;
		if ( CachedBounds.TryGetValue( resourcePath, out var bounds ) )
			return bounds;

		bounds = prefab.GetBounds();
		CachedBounds[resourcePath] = bounds;
		return bounds;
	}

	static float GetYawCorrection( BBox bounds )
	{
		var size = bounds.Size;
		return size.x > size.y ? 90.0f : 0.0f;
	}

}
