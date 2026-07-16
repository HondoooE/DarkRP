using System.Text.Json.Nodes;
using Sandbox.Driving;

/// <summary>
/// Payload for spawning local car prefabs from Assets/cars.
/// </summary>
public class CarSpawner : ISpawner
{
	private const string DefaultLicensePlate = "Vanto";

	public string DisplayName { get; private set; }
	public string Icon => Path;
	public string Data => SerializeData( Path, _metadata );
	public BBox Bounds { get; private set; }
	public bool IsReady => PrefabFile is not null && CarCatalog.IsCarPrefabPath( Path );
	public Task<bool> Loading { get; }
	public GameObject Prefab => PrefabFile is not null ? GameObject.GetPrefab( PrefabFile.ResourcePath ) : null;

	public PrefabFile PrefabFile { get; private set; }
	public Model MainModel { get; private set; }
	private List<StaticModelPart> StaticParts { get; } = new();
	public string Path { get; }
	private readonly CarSpawnMetadata _metadata;

	public CarSpawner( string path, string metadata = null )
	{
		Path = path;
		_metadata = ParseMetadata( metadata );
		DisplayName = CarCatalog.GetDisplayName( path );
		Loading = LoadAsync();
	}

	public static CarSpawner FromData( string data )
	{
		if ( TryParseData( data, out var path, out var metadata ) )
			return new CarSpawner( path, metadata );

		return new CarSpawner( data );
	}

	public static string SerializeMetadata( string tint, string licensePlate = DefaultLicensePlate )
	{
		return Json.Serialize( new CarSpawnMetadata( tint, licensePlate ) );
	}

	private async Task<bool> LoadAsync()
	{
		if ( !CarCatalog.IsCarPrefabPath( Path ) )
			return false;

		PrefabFile = await ResourceLibrary.LoadAsync<PrefabFile>( Path );
		if ( PrefabFile is null )
			return false;

		DisplayName = CarCatalog.GetDisplayName( PrefabFile.ResourcePath );
		StaticParts.Clear();

		foreach ( var part in ReadModelPartsFromPrefab( Path ) )
		{
			var model = await ResourceLibrary.LoadAsync<Model>( part.ModelPath );
			if ( model is null || model.IsError )
				continue;

			StaticParts.Add( part with { Model = model } );
		}

		MainModel = FindMainModel( StaticParts );
		Bounds = CalculateBounds( StaticParts );
		return true;
	}

	public void DrawPreview( Transform transform, Material overrideMaterial )
	{
		if ( !IsReady ) return;

		if ( MainModel is not null )
		{
			foreach ( var part in StaticParts )
			{
				Game.ActiveScene.DebugOverlay.Model( part.Model, transform: ToWorld( transform, part.Transform ), overlay: false, materialOveride: overrideMaterial );
			}

			return;
		}

		DrawBoundsPreview( transform, overrideMaterial );
	}

	public Task<List<GameObject>> Spawn( Transform transform, Player player )
	{
		if ( !IsReady || player is null )
			return Task.FromResult( new List<GameObject>() );

		if ( !HasVeloXRuntime() )
			return SpawnStaticModel( transform, player );

		var go = GameObject.Clone( PrefabFile, new CloneConfig
		{
			Transform = transform,
			StartEnabled = true
		} );

		EnsureVehicleInteraction( go );
		ApplyCarVisuals( go );
		go.Tags.Add( "removable" );
		Ownable.Set( go, player.Network.Owner );
		go.NetworkSpawn( true, null );

		return Task.FromResult( new List<GameObject> { go } );
	}

	private static void EnsureVehicleInteraction( GameObject go )
	{
		var controller = go.Components.Get<VeloX.VeloXCar>( FindMode.EverythingInSelfAndDescendants );
		if ( !controller.IsValid() )
			return;

		var car = go.Components.Get<Car>( FindMode.EverythingInSelf );
		if ( !car.IsValid() )
			car = go.Components.Create<Car>();

		car.Controller = controller;

		if ( car.Seats is null || car.Seats.Count == 0 )
			car.Seats = go.Components.GetAll<Seat>( FindMode.EverythingInSelfAndDescendants ).ToList();

		car.InstallPressTargets();
	}

	private Task<List<GameObject>> SpawnStaticModel( Transform transform, Player player )
	{
		if ( StaticParts.Count == 0 )
			return Task.FromResult( new List<GameObject>() );

		var depth = -Bounds.Mins.z;
		transform.Position += transform.Up * depth;

		var go = new GameObject( true, "car" );
		go.Tags.Add( "removable" );
		go.AddComponent<SpawnedProp>();
		go.WorldTransform = transform;

		foreach ( var part in StaticParts )
		{
			var partGo = new GameObject( true, part.Name );
			partGo.Parent = go;
			partGo.LocalTransform = part.Transform;

			var renderer = partGo.AddComponent<ModelRenderer>();
			renderer.Model = part.Model;
			renderer.MaterialGroup = part.MaterialGroup;
			renderer.MaterialOverride = part.MaterialOverride;
			renderer.Tint = ShouldTintStaticPart( part )
				? _metadata.TintColor
				: part.Tint;
		}

		var collider = go.AddComponent<BoxCollider>();
		collider.Scale = Bounds.Size;
		collider.Center = Bounds.Center;
		go.AddComponent<Rigidbody>();

		Ownable.Set( go, player.Network.Owner );
		go.NetworkSpawn( true, null );

		return Task.FromResult( new List<GameObject> { go } );
	}

	private void ApplyCarVisuals( GameObject go )
	{
		var paint = go.GetOrAddComponent<VehiclePaint>();
		paint.BodyColor = _metadata.TintColor;
		paint.Apply();
		ApplyLicensePlate( go, _metadata.LicensePlate );
	}

	private static bool ShouldTintStaticPart( StaticModelPart part )
	{
		return string.Equals( part.Name, "Body", StringComparison.OrdinalIgnoreCase );
	}

	private static void ApplyLicensePlate( GameObject go, string plateText )
	{
		var license = PlateFormats.Custom( string.IsNullOrWhiteSpace( plateText ) ? DefaultLicensePlate : plateText );

		foreach ( var plate in go.Components.GetAll<LicensePlateRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			plate.License = license;
			plate.Refresh();
		}

		foreach ( var plateObject in go.GetAllObjects( true ).Where( IsPlateObject ) )
		{
			EnsureLicensePlateRenderer( plateObject, license );
		}
	}

	private static void EnsureLicensePlateRenderer( GameObject plateObject, CarLicense license )
	{
		var numbersObject = GetOrCreateChild( plateObject, "nomer" );
		var regionObject = GetOrCreateChild( plateObject, "region" );
		var numbersDecal = EnsurePlateDecal( numbersObject, new Vector3( 0f, -0.140957505f, 0f ), new Vector2( 1f, 1f ) );
		var regionDecal = EnsurePlateDecal( regionObject, new Vector3( 0f, -0.140957505f, 0.8f ), new Vector2( 1f, 1f ) );

		var renderer = plateObject.Components.Get<LicensePlateRenderer>( FindMode.EverythingInSelf );
		if ( !renderer.IsValid() )
			renderer = plateObject.Components.Create<LicensePlateRenderer>();

		renderer.Numbers = numbersDecal;
		renderer.Region = regionDecal;
		renderer.CustomCenterOffset = 0f;
		renderer.License = license;
		renderer.Refresh();
	}

	private static GameObject GetOrCreateChild( GameObject parent, string name )
	{
		var child = parent.Children.FirstOrDefault( x => string.Equals( x.Name, name, StringComparison.OrdinalIgnoreCase ) );
		if ( child.IsValid() )
			return child;

		child = new GameObject( true, name );
		child.Parent = parent;
		return child;
	}

	private static Decal EnsurePlateDecal( GameObject go, Vector3 localPosition, Vector2 size )
	{
		var decal = go.Components.Get<Decal>( FindMode.EverythingInSelf );
		if ( !decal.IsValid() )
		{
			go.LocalPosition = localPosition;
			go.LocalRotation = Rotation.Identity;
			decal = go.Components.Create<Decal>();
		}

		if ( decal.Decals is null || decal.Decals.Count == 0 )
		{
			decal.Decals = [new DecalDefinition
			{
				ColorTexture = Texture.White,
				Tint = Color.White,
				ColorMix = 1f,
				Width = size.x,
				Height = size.y
			}];
		}

		decal.ColorTint = Color.White;
		decal.ColorMix = 1f;
		return decal;
	}

	private static bool IsPlateObject( GameObject go )
	{
		if ( !go.IsValid() )
			return false;

		if ( !string.Equals( go.Name, "plate", StringComparison.OrdinalIgnoreCase )
			&& !go.Name.StartsWith( "plate ", StringComparison.OrdinalIgnoreCase )
			&& !go.Name.StartsWith( "plate (", StringComparison.OrdinalIgnoreCase ) )
			return false;

		return go.Components.Get<LicensePlateRenderer>( FindMode.EverythingInSelf ).IsValid()
			|| go.Children.Any( child => string.Equals( child.Name, "nomer", StringComparison.OrdinalIgnoreCase )
				|| string.Equals( child.Name, "numbers", StringComparison.OrdinalIgnoreCase )
				|| string.Equals( child.Name, "region", StringComparison.OrdinalIgnoreCase ) );
	}

	private static Model FindMainModel( List<StaticModelPart> parts )
	{
		Model bestModel = null;
		var bestVolume = 0f;

		foreach ( var part in parts )
		{
			if ( part.Model is null || part.Model.IsError )
				continue;

			var size = part.Model.Bounds.Size;
			var volume = size.x * size.y * size.z;
			if ( volume <= bestVolume )
				continue;

			bestModel = part.Model;
			bestVolume = volume;
		}

		return bestModel;
	}

	private static BBox CalculateBounds( List<StaticModelPart> parts )
	{
		var bounds = BBox.FromPositionAndSize( Vector3.Zero, Vector3.One * 64f );
		var hasBounds = false;

		foreach ( var part in parts )
		{
			if ( part.Model is null || part.Model.IsError )
				continue;

			var partBounds = part.Model.Bounds.Transform( part.Transform );
			bounds = hasBounds ? bounds.AddBBox( partBounds ) : partBounds;
			hasBounds = true;
		}

		return bounds;
	}

	private static IEnumerable<StaticModelPart> ReadModelPartsFromPrefab( string resourcePath )
	{
		if ( !FileSystem.Mounted.FileExists( resourcePath ) )
			yield break;

		var root = JsonNode.Parse( FileSystem.Mounted.ReadAllText( resourcePath ) )?["RootObject"];
		if ( root is null )
			yield break;

		foreach ( var part in ReadModelParts( root, Transform.Zero, ignoreNodeTransform: true ) )
			yield return part;
	}

	private static IEnumerable<StaticModelPart> ReadModelParts( JsonNode node, Transform parentTransform, bool ignoreNodeTransform = false )
	{
		var localTransform = ignoreNodeTransform ? Transform.Zero : ReadTransform( node );
		var worldTransform = ToWorld( parentTransform, localTransform );

		if ( node["Components"] is JsonArray components )
		{
			foreach ( var component in components )
			{
				if ( component?["__type"]?.GetValue<string>() != "Sandbox.ModelRenderer" )
					continue;

				var modelPath = component["Model"]?.GetValue<string>();
				if ( string.IsNullOrWhiteSpace( modelPath ) )
					continue;

				yield return new StaticModelPart(
					node["Name"]?.GetValue<string>() ?? "model",
					modelPath,
					null,
					worldTransform,
					component["MaterialGroup"]?.GetValue<string>(),
					null,
					ReadColor( component["Tint"]?.GetValue<string>() )
				);
			}
		}

		if ( node["Children"] is not JsonArray children )
			yield break;

		foreach ( var child in children )
		{
			if ( child is null )
				continue;

			foreach ( var part in ReadModelParts( child, worldTransform ) )
				yield return part;
		}
	}

	private static Transform ReadTransform( JsonNode node )
	{
		return new Transform(
			ReadVector3( node["Position"]?.GetValue<string>(), Vector3.Zero ),
			ReadRotation( node["Rotation"]?.GetValue<string>() ),
			ReadVector3( node["Scale"]?.GetValue<string>(), Vector3.One )
		);
	}

	private static Vector3 ReadVector3( string value, Vector3 fallback )
	{
		if ( string.IsNullOrWhiteSpace( value ) )
			return fallback;

		var parts = value.Split( ',' );
		if ( parts.Length != 3 )
			return fallback;

		return new Vector3( ParseFloat( parts[0], fallback.x ), ParseFloat( parts[1], fallback.y ), ParseFloat( parts[2], fallback.z ) );
	}

	private static Rotation ReadRotation( string value )
	{
		if ( string.IsNullOrWhiteSpace( value ) )
			return Rotation.Identity;

		var parts = value.Split( ',' );
		if ( parts.Length != 4 )
			return Rotation.Identity;

		return new Rotation(
			ParseFloat( parts[0], 0f ),
			ParseFloat( parts[1], 0f ),
			ParseFloat( parts[2], 0f ),
			ParseFloat( parts[3], 1f )
		);
	}

	private static Color ReadColor( string value )
	{
		var vector = ReadVector3( value, Vector3.One );
		var alpha = 1f;
		if ( !string.IsNullOrWhiteSpace( value ) )
		{
			var parts = value.Split( ',' );
			if ( parts.Length >= 4 )
				alpha = ParseFloat( parts[3], 1f );
		}

		return new Color( vector.x, vector.y, vector.z, alpha );
	}

	private static float ParseFloat( string value, float fallback )
	{
		return float.TryParse( value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var result )
			? result
			: fallback;
	}

	private static Transform ToWorld( Transform root, Transform local )
	{
		return new Transform
		{
			Position = root.PointToWorld( local.Position ),
			Rotation = root.Rotation * local.Rotation,
			Scale = root.Scale * local.Scale
		};
	}

	private static void DrawBoundsPreview( Transform transform, Material overrideMaterial )
	{
		var size = BBox.FromPositionAndSize( Vector3.Zero, Vector3.One * 64f ).Size;
		var previewTransform = new Transform( transform.Position, transform.Rotation, transform.Scale * (size / 50f) );
		Game.ActiveScene.DebugOverlay.Model( Model.Cube, transform: previewTransform, overlay: false, materialOveride: overrideMaterial );
	}

	private static bool HasVeloXRuntime()
	{
		return Game.TypeLibrary.GetType<Component>( "VeloX.VeloXCar" ) is not null;
	}

	private static string SerializeData( string path, CarSpawnMetadata metadata )
	{
		return Json.Serialize( new CarSpawnerData( path, metadata ) );
	}

	private static bool TryParseData( string data, out string path, out string metadata )
	{
		path = data;
		metadata = null;

		if ( string.IsNullOrWhiteSpace( data ) || !data.TrimStart().StartsWith( "{" ) )
			return false;

		var parsed = Json.Deserialize<CarSpawnerData>( data );
		if ( parsed is null || string.IsNullOrWhiteSpace( parsed.Path ) )
			return false;

		path = parsed.Path;
		metadata = Json.Serialize( parsed.Metadata );
		return true;
	}

	private static CarSpawnMetadata ParseMetadata( string metadata )
	{
		if ( !string.IsNullOrWhiteSpace( metadata ) )
		{
			var parsed = Json.Deserialize<CarSpawnMetadata>( metadata );
			if ( parsed is not null )
				return parsed.Normalized();
		}

		return new CarSpawnMetadata( "1,1,1,1", DefaultLicensePlate );
	}

	private record StaticModelPart( string Name, string ModelPath, Model Model, Transform Transform, string MaterialGroup, Material MaterialOverride, Color Tint );

	private record CarSpawnerData( string Path, CarSpawnMetadata Metadata );

	private record CarSpawnMetadata( string Tint, string LicensePlate )
	{
		public Color TintColor => ReadColor( Tint );

		public CarSpawnMetadata Normalized()
		{
			return new CarSpawnMetadata(
				string.IsNullOrWhiteSpace( Tint ) ? "1,1,1,1" : Tint,
				string.IsNullOrWhiteSpace( LicensePlate ) ? DefaultLicensePlate : LicensePlate.Trim()
			);
		}
	}
}
