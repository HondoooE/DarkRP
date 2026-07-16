using Sandbox.UI;

namespace Sandbox;

public enum WeedPotGrowthStage
{
	Empty,
	Seeded,
	Growing,
	Ready,
	Dead
}

public sealed class WeedPotComponent : Component, Component.IPressable, Component.IDamageable
{
	public const int MaxOwnedPerPlayer = 5;

	[Property, Group( "Models" )] public Model EmptyModel { get; set; }
	[Property, Group( "Models" )] public Model SmallModel { get; set; }
	[Property, Group( "Models" )] public Model LargeModel { get; set; }

	[Sync] public WeedPotGrowthStage GrowthStage { get; set; } = WeedPotGrowthStage.Empty;
	[Sync] public TimeSince TimeSinceSeeded { get; set; }
	[Sync] public TimeSince TimeSinceWatered { get; set; }
	[Sync] public float Health { get; set; } = 50f;

	private ModelRenderer potRenderer;
	private WeedPotGrowthStage lastVisualStage = (WeedPotGrowthStage)(-1);
	private bool isHarvesting;

	protected override void OnStart()
	{
		ResolveRenderer();
		ApplyVisualState( true );
	}

	protected override void OnUpdate()
	{
		ResolveRenderer();

		if ( Networking.IsHost )
			UpdateGrowthState();

		ApplyVisualState();
	}

	bool IPressable.CanPress( IPressable.Event e )
	{
		var caller = e.Source.GameObject.Components.GetInDescendantsOrSelf<Player>();
		if ( !caller.IsValid() || !caller.IsLocalPlayer )
			return false;

		return GrowthStage is WeedPotGrowthStage.Empty
			or WeedPotGrowthStage.Ready
			or WeedPotGrowthStage.Dead;
	}

	bool IPressable.Press( IPressable.Event e )
	{
		RequestUse( GameObject.Id );
		return false;
	}

	bool IPressable.Pressing( IPressable.Event e ) => false;
	void IPressable.Release( IPressable.Event e ) { }

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		var caller = e.Source.GameObject.Components.GetInDescendantsOrSelf<Player>();
		if ( !caller.IsValid() || !caller.IsLocalPlayer )
			return null;

		return new IPressable.Tooltip( "Weed Pot", "local_florist", GetTooltipText() );
	}

	private string GetTooltipText()
	{
		return GrowthStage switch
		{
			WeedPotGrowthStage.Empty => "Touch with a seed",
			WeedPotGrowthStage.Seeded => $"Touch with a watering can - dies in {FormatInterval( WeedDealerConstants.WeedWaterDeadlineSeconds - TimeSinceSeeded )}",
			WeedPotGrowthStage.Growing => $"Growing - {GetGrowthPercent():0}% - harvest in {FormatInterval( WeedDealerConstants.WeedGrowthSeconds - TimeSinceWatered )}",
			WeedPotGrowthStage.Ready => "Harvest weed pack",
			WeedPotGrowthStage.Dead => "Dead plant - clear pot",
			_ => null
		};
	}

	private static string FormatInterval( float seconds )
	{
		var wholeSeconds = Math.Max( 0, (int)MathF.Ceiling( seconds ) );
		var minutes = wholeSeconds / 60;
		var remainder = wholeSeconds % 60;

		return minutes > 0 ? $"{minutes}m {remainder}s" : $"{remainder}s";
	}

	private float GetGrowthPercent()
	{
		if ( GrowthStage == WeedPotGrowthStage.Ready )
			return 100f;

		if ( GrowthStage != WeedPotGrowthStage.Growing )
			return 0f;

		return Math.Clamp( (float)TimeSinceWatered / WeedDealerConstants.WeedGrowthSeconds * 100f, 0f, 99f );
	}

	private void ResolveRenderer()
	{
		potRenderer ??= GetComponent<ModelRenderer>();
	}

	private void UpdateGrowthState()
	{
		if ( GrowthStage == WeedPotGrowthStage.Seeded && TimeSinceSeeded >= WeedDealerConstants.WeedWaterDeadlineSeconds )
		{
			GrowthStage = WeedPotGrowthStage.Dead;
			return;
		}

		if ( GrowthStage == WeedPotGrowthStage.Growing && TimeSinceWatered >= WeedDealerConstants.WeedGrowthSeconds )
		{
			GrowthStage = WeedPotGrowthStage.Ready;
		}
	}

	private void ApplyVisualState( bool force = false )
	{
		if ( !force && lastVisualStage == GrowthStage )
			return;

		lastVisualStage = GrowthStage;

		if ( !potRenderer.IsValid() )
			return;

		var newModel = GrowthStage switch
		{
			WeedPotGrowthStage.Growing => SmallModel,
			WeedPotGrowthStage.Ready => LargeModel,
			_ => EmptyModel
		};

		if ( newModel is not null )
			potRenderer.Model = newModel;

		GameObject.LocalScale = Vector3.One * (GrowthStage == WeedPotGrowthStage.Growing ? 2f : 1f);
	}

	public bool TryUseSupply( WeedGrowSupplyComponent supply )
	{
		if ( !Networking.IsHost || !supply.IsValid() )
			return false;

		var owner = Game.ActiveScene?.GetAllComponents<Player>()
			.FirstOrDefault( player => player.SteamId == supply.OwnerSteamId );
		if ( !owner.IsValid() )
			return false;

		if ( supply.SupplyType == WeedGrowSupplyType.Seed )
			return TryPlantSeed( owner );

		if ( supply.SupplyType == WeedGrowSupplyType.WateringCan )
			return TryWater( owner );

		return false;
	}

	private bool TryPlantSeed( Player player )
	{
		if ( GrowthStage != WeedPotGrowthStage.Empty )
			return false;

		GrowthStage = WeedPotGrowthStage.Seeded;
		TimeSinceSeeded = 0f;
		ApplyVisualState( true );

		BroadcastPotSound( WorldPosition, WeedDealerConstants.WeedPlantSoundPath );
		Notices.SendNotice( player.Network.Owner, "local_florist", Color.Green, "Seed planted. Water it before it dies.", 3 );
		return true;
	}

	private bool TryWater( Player player )
	{
		if ( GrowthStage != WeedPotGrowthStage.Seeded )
			return false;

		GrowthStage = WeedPotGrowthStage.Growing;
		TimeSinceWatered = 0f;
		ApplyVisualState( true );

		Notices.SendNotice( player.Network.Owner, "water_drop", Color.Cyan, "Plant watered. Wait until it is fully grown.", 3 );
		return true;
	}

	private void TryHarvest( Player player )
	{
		if ( isHarvesting || GrowthStage != WeedPotGrowthStage.Ready )
			return;

		isHarvesting = true;

		try
		{
			for ( var i = 0; i < WeedDealerConstants.WeedHarvestYield; i++ )
			{
				var dropPos = WorldPosition + Vector3.Up * 24f + Vector3.Random.WithZ( 0 ).Normal * 8f;
				SpawnWeedPackDrop( dropPos );
			}

			GrowthStage = WeedPotGrowthStage.Empty;
			ApplyVisualState( true );

			BroadcastPotSound( WorldPosition, WeedDealerConstants.WeedHarvestSoundPath );
			Notices.SendNotice( player.Network.Owner, "local_florist", Color.Green, "Harvested weed pack.", 3 );
		}
		finally
		{
			isHarvesting = false;
		}
	}

	private void ClearDeadPlant( Player player )
	{
		GrowthStage = WeedPotGrowthStage.Empty;
		ApplyVisualState( true );
		Notices.SendNotice( player.Network.Owner, "delete", Color.Orange, "Dead plant cleared.", 3 );
	}

	private static void SpawnWeedPackDrop( Vector3 position )
	{
		var prefab = GameObject.GetPrefab( WeedDealerConstants.WeedItemPrefab );
		if ( prefab is null )
			return;

		var drop = prefab.Clone( new CloneConfig
		{
			Transform = new Transform( position ),
			StartEnabled = false
		} );

		drop.Tags.Add( "removable" );
		drop.NetworkSpawn();
	}

	public static WeedPotComponent FindById( Guid gameObjectId )
	{
		return Game.ActiveScene?.GetAllComponents<WeedPotComponent>()
			.FirstOrDefault( pot => pot.GameObject.Id == gameObjectId );
	}

	[Rpc.Host]
	public static void RequestUse( Guid gameObjectId )
	{
		var pot = FindById( gameObjectId );
		var player = Player.FindForConnection( Rpc.Caller );
		if ( !pot.IsValid() || !player.IsValid() || pot.isHarvesting )
			return;

		switch ( pot.GrowthStage )
		{
			case WeedPotGrowthStage.Ready:
				pot.TryHarvest( player );
				break;
			case WeedPotGrowthStage.Dead:
				pot.ClearDeadPlant( player );
				break;
		}
	}

	[Rpc.Broadcast]
	private static void BroadcastPotSound( Vector3 position, string soundPath )
	{
		Sound.Play( soundPath, position );
	}

	public void OnDamage( in DamageInfo info )
	{
		if ( !Networking.IsHost )
			return;

		Health -= info.Damage;
		if ( Health <= 0f )
			GameObject.Destroy();
	}

	public static int CountOwned( Connection owner )
	{
		if ( owner is null || Game.ActiveScene is null )
			return 0;

		return Game.ActiveScene.GetAllComponents<WeedPotComponent>()
			.Count( x => x.IsValid() && x.GameObject.GetComponent<Ownable>()?.Owner == owner );
	}

	public static int DestroyOwned( Connection owner )
	{
		if ( !Networking.IsHost || owner is null || Game.ActiveScene is null )
			return 0;

		var ownedPots = Game.ActiveScene.GetAllComponents<WeedPotComponent>()
			.Where( x => x.IsValid() && x.GameObject.GetComponent<Ownable>()?.Owner == owner )
			.ToArray();

		foreach ( var pot in ownedPots )
		{
			pot.GameObject.Destroy();
		}

		return ownedPots.Length;
	}

	public static bool TrySpawn( Player owner )
	{
		if ( !Networking.IsHost || !owner.IsValid() )
			return false;

		var prefab = GameObject.GetPrefab( WeedDealerConstants.WeedPotPrefab );
		if ( prefab is null )
		{
			Log.Warning( $"Prefab not found: {WeedDealerConstants.WeedPotPrefab}" );
			return false;
		}

		var eyes = owner.EyeTransform;
		var trace = Game.SceneTrace.Ray( eyes.Position, eyes.Position + eyes.Forward * 200f )
			.IgnoreGameObject( owner.GameObject )
			.WithoutTags( "player" )
			.Run();

		var up = trace.Normal.Length.AlmostEqual( 0f ) ? Vector3.Up : trace.Normal;
		var forward = owner.WorldRotation.Forward.WithZ( 0 ).Normal;
		if ( forward.Length.AlmostEqual( 0f ) )
			forward = Vector3.Forward;

		var spawnTransform = new Transform( trace.EndPosition + up * 2f, Rotation.LookAt( forward, up ) );

		var potObject = prefab.Clone( new CloneConfig
		{
			Transform = spawnTransform,
			StartEnabled = false
		} );

		var pot = potObject.GetComponent<WeedPotComponent>( true );
		if ( !pot.IsValid() )
		{
			potObject.Destroy();
			return false;
		}

		pot.GrowthStage = WeedPotGrowthStage.Empty;
		pot.Health = 50f;

		potObject.Tags.Add( "removable" );
		Ownable.Set( potObject, owner.Network.Owner );
		potObject.NetworkSpawn();

		if ( potObject.GetComponent<Rigidbody>() is { } rb )
			rb.Velocity = owner.Controller.Velocity;

		return true;
	}
}
